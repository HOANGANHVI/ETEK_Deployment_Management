using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Chart aggregates and status filter over the mirror. Fixtures use the REAL field names with invented values.</summary>
public class SummaryTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", "true");
        b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
    });

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(
            R("project", "p1", """{"Id":"p1","Code":"A","Name":"One","Status":"1","StatusReality":"5","Priority":2,"DateFrom":"2026-01-01T00:00:00","DateTo":"2026-06-30T00:00:00"}"""),
            R("project", "p2", """{"Id":"p2","Code":"B","Name":"Two","Status":"1","StatusReality":"5","Priority":4,"DateFrom":"2026-03-01T00:00:00","DateTo":"2026-06-15T00:00:00"}"""),
            R("project", "p3", """{"Id":"p3","Code":"C","Name":"Three","Status":"5","StatusReality":null,"Priority":2,"DateFrom":null,"DateTo":null}"""),
            R("solution", "s1", """{"Id":"s1","Code":"G1","Name":"S","Status":3,"PlanDueDate":"2026-05-29T00:00:00"}"""),
            R("solution", "s2", """{"Id":"s2","Code":"G2","Name":"S2","Status":3,"PlanDueDate":null}"""),
            R("customer_requirement", "r1", """{"Id":"r1","Code":"Y1","Name":"R","Status":2,"NgayKHCanBG":"2026-09-29T00:00:00"}"""),
            R("project_plan", "p1", """[{"Id":"i1","DoneRatio":0,"Status":1},{"Id":"i2","DoneRatio":37,"Status":2},{"Id":"i3","DoneRatio":100,"Status":3},{"Id":"i4","DoneRatio":100,"Status":3},{"Id":"i5","DoneRatio":null,"Status":null}]"""));
        c.SaveChanges();
    }

    private static int Cnt(JsonElement arr, string key) => arr.EnumerateArray().First(b => b.GetProperty("key").GetString() == key).GetProperty("count").GetInt32();

    [Fact]
    public async Task Summary_counts_raw_values_and_every_chart_adds_up_to_its_record_count()
    {
        Seed(); using var f = Factory();
        var s = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary");
        Assert.Equal((3, 2, 1, 5), (s.GetProperty("projects").GetInt32(), s.GetProperty("solutions").GetInt32(), s.GetProperty("requirements").GetInt32(), s.GetProperty("planItems").GetInt32()));
        var st = s.GetProperty("projectsByStatus");
        Assert.Equal(2, Cnt(st, "1")); Assert.Equal(1, Cnt(st, "5"));
        Assert.Equal(1, Cnt(s.GetProperty("projectsByStatusReality"), "(trống)"));   // missing is shown, not hidden
        foreach (var name in new[] { "projectsByStatus", "projectsByStatusReality", "projectsByPriority", "projectsByDateToMonth" })
            Assert.Equal(3, s.GetProperty(name).EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
        Assert.Equal(2, s.GetProperty("solutionsByStatus").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
        Assert.Equal(5, s.GetProperty("planItemsByDoneRatio").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
        Assert.Equal(5, s.GetProperty("planItemsByStatus").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
    }

    [Fact]
    public async Task Month_buckets_are_chronological_with_missing_last()
    {
        Seed(); using var f = Factory();
        var m = (await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary")).GetProperty("projectsByDateToMonth");
        Assert.Equal(["2026-06", "(trống)"], m.EnumerateArray().Select(b => b.GetProperty("key").GetString()).ToArray());
        Assert.Equal(2, Cnt(m, "2026-06"));
    }

    [Fact]
    public async Task DoneRatio_is_grouped_into_fixed_ranges()
    {
        Seed(); using var f = Factory();
        var d = (await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary")).GetProperty("planItemsByDoneRatio");
        Assert.Equal(["0", "1–49", "100", "(trống)"], d.EnumerateArray().Select(b => b.GetProperty("key").GetString()).ToArray());
        Assert.Equal(2, Cnt(d, "100"));
    }

    [Fact]
    public async Task Timeline_only_contains_projects_with_both_dates_in_start_order()
    {
        Seed(); using var f = Factory();
        var t = (await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary")).GetProperty("projectTimeline");
        Assert.Equal(["A", "B"], t.EnumerateArray().Select(i => i.GetProperty("code").GetString()).ToArray());
    }

    [Fact]
    public async Task Empty_mirror_gives_zero_counts_not_sample_numbers()
    {
        using var f = Factory();
        var s = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary");
        Assert.Equal(0, s.GetProperty("projects").GetInt32());
        Assert.Equal(0, s.GetProperty("projectsByStatus").GetArrayLength());
        Assert.Equal(0, s.GetProperty("projectTimeline").GetArrayLength());
    }

    [Theory]
    [InlineData("/api/sys/projects?status=1", 2)]
    [InlineData("/api/sys/projects?status=5", 1)]
    [InlineData("/api/sys/projects?status=99", 0)]
    [InlineData("/api/sys/solutions?status=3", 2)]
    [InlineData("/api/sys/customer-requirements?status=2", 1)]
    public async Task Status_filter_matches_the_raw_value_exactly(string url, int expected)
    {
        Seed(); using var f = Factory();
        Assert.Equal(expected, (await f.CreateClient().GetFromJsonAsync<JsonElement>(url)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Summary_needs_the_same_access_as_other_reads()
    {
        Seed();
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "false");
            b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
        });
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/sys/summary")).StatusCode);
    }
}
