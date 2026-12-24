using ETEK.DeploymentManagement.Infrastructure.Hrm;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

public class NameMatchingTests
{
    [Theory]
    [InlineData("Vũ Hoàng Giang", "vu hoang giang")]
    [InlineData("  VŨ   HOÀNG GIANG ", "vu hoang giang")]
    [InlineData("Đặng Văn Đức", "dang van duc")]
    [InlineData("Vũ Duy Khanh - P09", "vu duy khanh")]
    [InlineData("Nguyễn Đức Tuấn", "nguyen duc tuan")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Names_are_normalized_without_diacritics_case_spacing_or_department_suffix(string? input, string expected) =>
        Assert.Equal(expected, NameNormalizer.Normalize(input));

    private static PersonRef P(string id, string? name) => new(id, name);

    [Fact]
    public void A_one_to_one_name_match_is_proposed()
    {
        var r = Assert.Single(HrmEmployeeMatcher.Match([P("h1", "Vũ Duy Khanh - P09")], [P("s1", "Vu Duy Khanh"), P("s2", "Khác")]));
        Assert.Equal((LinkStatus.Proposed, "s1"), (r.Status, r.SysEmployeeId));
    }

    [Fact]
    public void Two_SYS_people_with_the_same_name_are_ambiguous_and_never_linked_automatically()
    {
        var r = Assert.Single(HrmEmployeeMatcher.Match([P("h1", "Nguyễn Văn A")], [P("s1", "Nguyen Van A"), P("s2", "NGUYỄN VĂN A")]));
        Assert.Equal(LinkStatus.Ambiguous, r.Status);
        Assert.Null(r.SysEmployeeId);
        Assert.Equal(["s1", "s2"], r.Candidates);
    }

    [Fact]
    public void Two_HRM_people_with_the_same_name_are_ambiguous_even_when_SYS_has_one()
    {
        var res = HrmEmployeeMatcher.Match([P("h1", "Nguyễn Văn A"), P("h2", "Nguyen Van A")], [P("s1", "Nguyễn Văn A")]);
        Assert.All(res, r => Assert.Equal((LinkStatus.Ambiguous, null as string), (r.Status, r.SysEmployeeId)));
    }

    [Fact]
    public void No_name_or_no_match_is_unmatched()
    {
        var res = HrmEmployeeMatcher.Match([P("h1", null), P("h2", "Không Có")], [P("s1", "Nguyễn Văn A")]);
        Assert.All(res, r => Assert.Equal(LinkStatus.Unmatched, r.Status));
    }
}

public sealed class HrmLinkApiTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymous = true) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", anonymous.ToString());
        b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
    });

    private void SeedSys()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord E(string id, string name, string code) => new() { Dataset = "employee", SysId = id, PayloadHash = id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t,
            PayloadJson = $$"""{"EmployeeId":"{{id}}","EmployeeCode":"{{code}}","EmployeeName":"{{name}}"}""" };
        c.SysRecords.AddRange(E("s-giang", "Vũ Hoàng Giang", "NV01121"), E("s-a1", "Nguyễn Văn A", "NV1"), E("s-a2", "Nguyễn Văn A", "NV2"));
        c.SaveChanges();
    }

    private static HttpRequestMessage Post(string url, object? body = null)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body ?? new { }) };
        r.Headers.Add("X-ETEK-UI", "1");
        return r;
    }

    private static readonly object Hrm = new { employees = new[] { new { id = "1", name = "Vũ Hoàng Giang - P09" }, new { id = "2", name = "Nguyen Van A" }, new { id = "3", name = "Người Lạ" } } };

    [Fact]
    public async Task Propose_stores_matches_and_a_person_must_still_approve_them()
    {
        SeedSys(); using var f = Factory(); var http = f.CreateClient();
        var s = await (await http.SendAsync(Post("/api/hrm/employee-links/propose", Hrm))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((3, 1, 0, 1, 1), (s.GetProperty("total").GetInt32(), s.GetProperty("proposed").GetInt32(), s.GetProperty("approved").GetInt32(), s.GetProperty("ambiguous").GetInt32(), s.GetProperty("unmatched").GetInt32()));

        var list = await http.GetFromJsonAsync<JsonElement>("/api/hrm/employee-links");
        var g = list.GetProperty("items").EnumerateArray().First(i => i.GetProperty("hrmEmployeeId").GetString() == "1");
        Assert.Equal(("Proposed", "s-giang", "NV01121"), (g.GetProperty("status").GetString(), g.GetProperty("sysEmployeeId").GetString(), g.GetProperty("sysCode").GetString()));

        var ok = await http.SendAsync(Post("/api/hrm/employee-links/1/approve"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("Approved", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_ambiguous_row_needs_the_person_to_pick_a_real_SYS_employee()
    {
        SeedSys(); using var f = Factory(); var http = f.CreateClient();
        await http.SendAsync(Post("/api/hrm/employee-links/propose", Hrm));
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Post("/api/hrm/employee-links/2/approve"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Post("/api/hrm/employee-links/2/approve", new { sysEmployeeId = "not-in-sys" }))).StatusCode);
        var ok = await http.SendAsync(Post("/api/hrm/employee-links/2/approve", new { sysEmployeeId = "s-a2" }));
        Assert.Equal("s-a2", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sysEmployeeId").GetString());
    }

    [Fact]
    public async Task A_new_proposal_never_overrides_a_decision_a_person_made()
    {
        SeedSys(); using var f = Factory(); var http = f.CreateClient();
        await http.SendAsync(Post("/api/hrm/employee-links/propose", Hrm));
        await http.SendAsync(Post("/api/hrm/employee-links/1/reject"));
        var s = await (await http.SendAsync(Post("/api/hrm/employee-links/propose", Hrm))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, s.GetProperty("rejected").GetInt32());
        Assert.Equal(0, s.GetProperty("proposed").GetInt32());
    }

    [Fact]
    public async Task Changes_need_the_UI_header_and_unknown_ids_are_404()
    {
        SeedSys(); using var f = Factory(); var http = f.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/hrm/employee-links/propose", Hrm)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Post("/api/hrm/employee-links/zzz/reject"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Post("/api/hrm/employee-links/propose", new { employees = Array.Empty<object>() }))).StatusCode);
    }

    [Fact]
    public async Task Without_a_signed_in_Department_Head_the_links_are_401()
    {
        using var f = Factory(anonymous: false); var http = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/hrm/employee-links")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Post("/api/hrm/employee-links/propose", Hrm))).StatusCode);
    }

    private sealed class StubFn(Func<HttpRequestMessage, string> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(r)) });
    }

    private sealed class Stub(HttpStatusCode code, string body, Action<HttpRequestMessage>? seen = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { seen?.Invoke(r); return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) }); }
    }

    private WebApplicationFactory<Program> WithHrm(HttpStatusCode code, string body, Action<HttpRequestMessage>? seen = null, string token = "t-0")
        => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("Database:MigrateOnStartup", "false");
            b.UseSetting("Access:AllowAnonymousRead", "true");
            b.UseSetting("Credentials:Key", "test-key-for-hrm-token");
            b.UseSetting("HrmIntegration:BaseUrl", "https://hrm.example.test");
            b.UseSetting("HrmIntegration:Token", token);
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                s.AddHttpClient("hrm").ConfigurePrimaryHttpMessageHandler(() => new Stub(code, body, seen));
            });
        });

    [Fact]
    public void The_HRM_employee_list_is_read_by_id_and_full_name()
    {
        var p = ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient.Parse("{\"data\":[{\"id\":1610,\"fullname\":\"Vũ Hoàng Giang\",\"code\":\"61711340\"},{\"id\":7,\"name\":\"Chỉ có name\"},{\"name\":\"Không id\"}]}");
        Assert.Equal([new PersonRef("1610", "Vũ Hoàng Giang"), new PersonRef("7", "Chỉ có name")], p);
    }

    [Fact]
    public async Task Import_without_a_token_is_a_409_and_calls_nobody()
    {
        SeedSys(); using var f = Factory(); var http = f.CreateClient();
        Assert.Equal(HttpStatusCode.Conflict, (await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"))).StatusCode);
    }

    [Fact]
    public async Task Import_reads_HRM_with_one_GET_and_proposes_links()
    {
        SeedSys(); var calls = new List<HttpRequestMessage>();
        using var f = WithHrm(HttpStatusCode.OK, "{\"data\":[{\"id\":1,\"fullname\":\"Vũ Hoàng Giang - P09\"},{\"id\":3,\"fullname\":\"Người Lạ\"}]}", r => calls.Add(r)); var http = f.CreateClient();
        var res = await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var s = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((2, 1, 1), (s.GetProperty("total").GetInt32(), s.GetProperty("proposed").GetInt32(), s.GetProperty("unmatched").GetInt32()));
        var c = Assert.Single(calls);
        Assert.Equal(HttpMethod.Get, c.Method);
        Assert.Equal("Bearer", c.Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task A_rejected_HRM_token_stops_after_one_request_and_is_reported()
    {
        SeedSys(); var calls = 0;
        using var f = WithHrm(HttpStatusCode.Unauthorized, "{}", _ => calls++); var http = f.CreateClient();
        var res = await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"));
        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.Equal("TokenRejected", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Equal(1, calls);
    }

    private static HttpRequestMessage Put(string url, object body)
    {
        var r = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
        r.Headers.Add("X-ETEK-UI", "1");
        return r;
    }

    [Fact]
    public async Task A_token_pasted_in_the_app_is_stored_encrypted_used_and_never_returned()
    {
        SeedSys(); var auth = new List<string?>();
        using var f = WithHrm(HttpStatusCode.OK, "{\"data\":[{\"id\":1,\"fullname\":\"Vũ Hoàng Giang\"}]}", r => auth.Add(r.Headers.Authorization?.Parameter), token: "");
        var http = f.CreateClient();
        Assert.Equal(HttpStatusCode.Conflict, (await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"))).StatusCode);

        var save = await http.SendAsync(Put("/api/hrm/token", new { token = "secret-token value-123" }));
        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);          // spaces inside are refused
        save = await http.SendAsync(Put("/api/hrm/token", new { token = "Bearer secret-token-value-123" }));
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var body = await save.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-token-value", body);
        Assert.Contains("\"source\":\"app\"", body);

        using (var c = _db.NewContext()) Assert.DoesNotContain("secret-token-value", c.HrmTokens.Single().TokenCipher);
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"))).StatusCode);
        Assert.Equal("secret-token-value-123", Assert.Single(auth));
        Assert.DoesNotContain("secret-token-value", await http.GetStringAsync("/api/hrm/token"));
    }

    [Fact]
    public async Task Once_HRM_refuses_a_saved_token_it_is_not_sent_again_until_a_new_one_is_saved()
    {
        SeedSys(); var calls = 0;
        using var f = WithHrm(HttpStatusCode.Unauthorized, "{}", _ => calls++, token: ""); var http = f.CreateClient();
        await http.SendAsync(Put("/api/hrm/token", new { token = "expired-token-value-1" }));
        Assert.Equal(HttpStatusCode.BadGateway, (await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await http.SendAsync(Post("/api/hrm/employee-links/import-from-hrm"))).StatusCode);
        Assert.Equal(1, calls);                                              // the second click made no request
        Assert.Contains("\"rejected\":true", await http.GetStringAsync("/api/hrm/token"));
        await http.SendAsync(Put("/api/hrm/token", new { token = "fresh-token-value-22" }));
        Assert.Contains("\"rejected\":false", await http.GetStringAsync("/api/hrm/token"));
    }

    private const string Task1 = "{\"id\":756,\"code\":\"ETEK.TASK.NB.26.0183\",\"title\":\"Việc A\",\"task_type_text\":\"Nhiệm vụ cụ thể\",\"status\":4,\"status_text\":\"Đang thực hiện\",\"assignee_id\":1783,\"assignee_name\":\"Vũ Hoàng Giang\",\"start_date\":\"23/12/2020\",\"due_date\":\"26/12/2020\",\"due_time\":\"17:30\",\"estimated_time\":4,\"deadline_state_text\":\"Trong hạn\"}";
    private const string Task2 = "{\"id\":757,\"code\":\"ETEK.TASK.NB.26.0184\",\"title\":\"Việc B\",\"status\":8,\"status_text\":\"Hoàn thành\",\"assignee_id\":1783,\"due_date\":\"01/01/2020\"}";
    private const string Task3 = "{\"id\":758,\"code\":\"ETEK.TASK.NB.26.0185\",\"title\":\"Việc C\",\"status\":3,\"status_text\":\"Chờ bắt đầu\",\"assignee_id\":1783,\"due_date\":\"31/12/2099\"}";

    [Fact]
    public void HRM_task_rows_are_read_with_dd_MM_yyyy_dates_and_the_page_count()
    {
        var (items, last) = ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient.ParseTasks("{\"data\":[" + Task1 + "],\"meta\":{\"last_page\":3}}");
        var t = Assert.Single(items);
        Assert.Equal(3, last);
        Assert.Equal(("756", 4, "1783", new DateOnly(2020, 12, 26), 4m), (t.HrmTaskId, t.StatusCode, t.AssigneeHrmId, t.DueDate, t.EstimatedHours));
        Assert.Null(ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient.Date("2020-12-26"));   // other formats are not guessed
    }

    [Fact]
    public void Only_status_8_is_done_and_overdue_is_computed_from_the_due_date_not_taken_from_HRM_text()
    {
        var today = new DateOnly(2026, 12, 24);
        Assert.Equal("Done", HrmTaskState.Of(8, new DateOnly(2020, 1, 1), today));
        Assert.Equal("Overdue", HrmTaskState.Of(4, new DateOnly(2026, 12, 23), today));
        Assert.Equal("Open", HrmTaskState.Of(4, new DateOnly(2026, 12, 24), today));   // due today is not overdue
        Assert.Equal("Open", HrmTaskState.Of(3, null, today));
    }

    [Fact]
    public async Task Task_import_walks_every_page_is_idempotent_and_tasks_show_only_through_an_approved_link()
    {
        SeedSys(); var urls = new List<string>();
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.UseSetting("Credentials:Key", "k"); b.UseSetting("HrmIntegration:BaseUrl", "https://hrm.example.test"); b.UseSetting("HrmIntegration:Token", "t-0123456789");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                s.AddHttpClient("hrm").ConfigurePrimaryHttpMessageHandler(() => new StubFn(r =>
                {
                    urls.Add(r.RequestUri!.PathAndQuery);
                    return r.RequestUri.Query.Contains("page=1") ? "{\"data\":[" + Task1 + "," + Task2 + "],\"meta\":{\"last_page\":2}}" : "{\"data\":[" + Task3 + "],\"meta\":{\"last_page\":2}}";
                }));
            });
        });
        var http = f.CreateClient();
        var r = await (await http.SendAsync(Post("/api/hrm/tasks/import"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((2, 3, 3, 0), (r.GetProperty("pages").GetInt32(), r.GetProperty("fetched").GetInt32(), r.GetProperty("added").GetInt32(), r.GetProperty("updated").GetInt32()));
        r = await (await http.SendAsync(Post("/api/hrm/tasks/import"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((0, 3), (r.GetProperty("added").GetInt32(), r.GetProperty("updated").GetInt32()));   // same data again: no duplicates
        Assert.All(urls, u => Assert.StartsWith("/api/v1/assign/tasks?", u));

        // not linked yet: nothing is shown for the person
        var none = await http.GetFromJsonAsync<JsonElement>("/api/hrm/tasks?sysEmployeeId=s-giang");
        Assert.False(none.GetProperty("linked").GetBoolean()); Assert.Equal(0, none.GetProperty("items").GetArrayLength());

        await http.SendAsync(Post("/api/hrm/employee-links/propose", new { employees = new[] { new { id = "1783", name = "Vũ Hoàng Giang" } } }));
        await http.SendAsync(Post("/api/hrm/employee-links/1783/approve"));
        var mine = await http.GetFromJsonAsync<JsonElement>("/api/hrm/tasks?sysEmployeeId=s-giang");
        var c = mine.GetProperty("counts");
        Assert.Equal((3, 1, 1, 1), (c.GetProperty("total").GetInt32(), c.GetProperty("open").GetInt32(), c.GetProperty("overdue").GetInt32(), c.GetProperty("done").GetInt32()));
        Assert.Equal("ETEK.TASK.NB.26.0183", mine.GetProperty("items")[0].GetProperty("code").GetString());   // overdue first
    }

    private const string Meet1 = "{\"id\":5050,\"code\":\"ETEK.MET.NB.26.0033\",\"name\":\"Tổng kết\",\"meeting_type_name\":\"Họp nội bộ\",\"status\":2,\"status_name\":\"Chốt lịch\",\"location\":\"Phòng lớn\",\"start_date\":\"23/12/2099\",\"start_time\":\"09:30\",\"end_date\":\"23/12/2099\",\"end_time\":\"11:20\",\"duration_minutes\":110,\"company_members\":[{\"employee_id\":1783,\"name\":\"Vũ Hoàng Giang\",\"role\":\"Thành viên\",\"attendance_status\":\"pending\"},{\"employee_id\":9,\"name\":\"Người khác\"},{\"employee_id\":1783,\"name\":\"Trùng\"}]}";
    private const string Meet2 = "{\"id\":5051,\"code\":\"ETEK.MET.NB.26.0034\",\"name\":\"Đã qua\",\"status\":2,\"start_date\":\"01/01/2020\",\"start_time\":\"09:00\",\"end_date\":\"01/01/2020\",\"end_time\":\"10:00\",\"company_members\":[{\"employee_id\":1783,\"name\":\"Vũ Hoàng Giang\"}]}";
    private const string Meet3 = "{\"id\":5052,\"code\":\"ETEK.MET.NB.26.0035\",\"name\":\"Hủy\",\"status\":4,\"status_name\":\"Hủy\",\"start_date\":\"01/01/2099\",\"start_time\":\"09:00\",\"end_date\":\"01/01/2099\",\"end_time\":\"10:00\",\"company_members\":[{\"employee_id\":1783,\"name\":\"Vũ Hoàng Giang\"}]}";

    [Fact]
    public void HRM_meetings_are_read_with_their_members_once_each()
    {
        var (items, last) = ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient.ParseMeetings("{\"data\":[" + Meet1 + "],\"meta\":{\"last_page\":4}}");
        var m = Assert.Single(items);
        Assert.Equal((4, "5050", 110, new DateOnly(2099, 12, 23)), (last, m.HrmMeetingId, m.DurationMinutes, m.StartDate));
        Assert.Equal(["1783", "9"], m.Members.Select(x => x.EmployeeHrmId));   // the duplicate member is dropped
    }

    [Fact]
    public void A_cancelled_meeting_is_cancelled_otherwise_the_end_time_in_Vietnam_decides_upcoming_or_past()
    {
        var now = new DateTime(2026, 12, 24, 10, 0, 0);
        var d = new DateOnly(2026, 12, 24);
        Assert.Equal("Cancelled", HrmMeetingState.Of(4, d, "17:00", d, now));
        Assert.Equal("Upcoming", HrmMeetingState.Of(2, d, "10:30", d, now));
        Assert.Equal("Past", HrmMeetingState.Of(2, d, "09:30", d, now));
        Assert.Equal("Upcoming", HrmMeetingState.Of(2, null, null, null, now));
    }

    [Fact]
    public async Task Meeting_import_is_idempotent_and_meetings_show_only_through_an_approved_link()
    {
        SeedSys();
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.UseSetting("Credentials:Key", "k"); b.UseSetting("HrmIntegration:BaseUrl", "https://hrm.example.test"); b.UseSetting("HrmIntegration:Token", "t-0123456789");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                s.AddHttpClient("hrm").ConfigurePrimaryHttpMessageHandler(() => new StubFn(r => "{\"data\":[" + Meet1 + "," + Meet2 + "," + Meet3 + "],\"meta\":{\"last_page\":1}}"));
            });
        });
        var http = f.CreateClient();
        var r = await (await http.SendAsync(Post("/api/hrm/meetings/import"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 3, 3), (r.GetProperty("pages").GetInt32(), r.GetProperty("fetched").GetInt32(), r.GetProperty("added").GetInt32()));
        r = await (await http.SendAsync(Post("/api/hrm/meetings/import"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((0, 3), (r.GetProperty("added").GetInt32(), r.GetProperty("updated").GetInt32()));
        using (var c = _db.NewContext()) Assert.Equal(4, c.HrmMeetingMembers.Count());   // no duplicated members after a second import

        var none = await http.GetFromJsonAsync<JsonElement>("/api/hrm/meetings?sysEmployeeId=s-giang");
        Assert.False(none.GetProperty("linked").GetBoolean()); Assert.Equal(0, none.GetProperty("items").GetArrayLength());

        await http.SendAsync(Post("/api/hrm/employee-links/propose", new { employees = new[] { new { id = "1783", name = "Vũ Hoàng Giang" } } }));
        await http.SendAsync(Post("/api/hrm/employee-links/1783/approve"));
        var mine = await http.GetFromJsonAsync<JsonElement>("/api/hrm/meetings?sysEmployeeId=s-giang");
        var c2 = mine.GetProperty("counts");
        Assert.Equal((3, 1, 1, 1), (c2.GetProperty("total").GetInt32(), c2.GetProperty("upcoming").GetInt32(), c2.GetProperty("past").GetInt32(), c2.GetProperty("cancelled").GetInt32()));
        Assert.Equal("ETEK.MET.NB.26.0033", mine.GetProperty("items")[0].GetProperty("code").GetString());   // upcoming first
    }

    private const string TaskDetail = "{\"code\":200,\"data\":{\"id\":756,\"code\":\"ETEK.TASK.NB.26.0183\",\"title\":\"Xây dựng phương án\",\"description\":\"<p>Dòng 1</p><p>Dòng &amp; 2<script>x()</script></p>\",\"status_text\":\"Đang thực hiện\",\"assignee_label\":\"Ngô Hanh Hà\",\"due_date\":\"26/12/2026\",\"due_time\":\"17:30\",\"progress_percent\":40,\"checklists\":[{\"title\":\"Khảo sát kho\"}],\"history\":[{\"changed_at\":\"23/12/2026\",\"changed_by_name\":\"Tuấn\",\"action\":\"status\",\"old_value\":\"3\",\"new_value\":\"4\"}]}}";

    [Fact]
    public void HRM_task_detail_keeps_the_content_as_plain_text_and_lists_what_it_has()
    {
        var d = HrmDetailParser.ParseTask(TaskDetail);
        Assert.Equal("ETEK.TASK.NB.26.0183", d.Code);
        Assert.Contains(d.Fields, f => f is { Label: "Người thực hiện", Value: "Ngô Hanh Hà" });
        Assert.Contains(d.Fields, f => f is { Label: "Hạn", Value: "26/12/2026 17:30" });
        var desc = Assert.Single(d.Texts, t => t.Label == "Mô tả").Text;
        Assert.DoesNotContain("<", desc); Assert.Contains("Dòng & 2", desc);
        Assert.Equal("Khảo sát kho", Assert.Single(d.Lists, l => l.Title == "Checklist").Items[0]);
        Assert.Contains("Tuấn", Assert.Single(d.Lists, l => l.Title == "Lịch sử thay đổi").Items[0]);
        Assert.Throws<HrmFetchException>(() => HrmDetailParser.ParseTask("[]"));
    }

    [Fact]
    public async Task Opening_a_task_reads_HRM_once_only_for_tasks_already_in_the_mirror()
    {
        SeedSys(); var urls = new List<string>();
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.UseSetting("Credentials:Key", "k"); b.UseSetting("HrmIntegration:BaseUrl", "https://hrm.example.test"); b.UseSetting("HrmIntegration:Token", "t-0123456789");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                s.AddHttpClient("hrm").ConfigurePrimaryHttpMessageHandler(() => new StubFn(r =>
                {
                    urls.Add(r.Method + " " + r.RequestUri!.PathAndQuery);
                    return r.RequestUri.AbsolutePath.EndsWith("/tasks") ? "{\"data\":[" + Task1 + "],\"meta\":{\"last_page\":1}}" : TaskDetail;
                }));
            });
        });
        var http = f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/hrm/tasks/756/detail")).StatusCode);   // not in the mirror yet
        Assert.Empty(urls);
        await http.SendAsync(Post("/api/hrm/tasks/import")); urls.Clear();
        var id = _db.NewContext().HrmTasks.Select(t => t.HrmTaskId).First();
        var d = await http.GetFromJsonAsync<JsonElement>($"/api/hrm/tasks/{id}/detail");
        Assert.Equal("task", d.GetProperty("kind").GetString());
        Assert.Equal(["GET /api/v1/assign/tasks/756"], urls);
    }

    private sealed class StubRes(Func<HttpRequestMessage, (HttpStatusCode, string)> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { var (c, b) = f(r); return Task.FromResult(new HttpResponseMessage(c) { Content = new StringContent(b) }); }
    }

    [Fact]
    public void Group_lists_are_read_by_id_and_name_only_and_group_tasks_use_ISO_dates()
    {
        var (ws, paged) = HrmEmployeeClient.ParseWorkspaces("{\"data\":[{\"type\":\"space\",\"workspace\":{\"id\":205,\"name\":\"Nhóm A\"},\"last_message\":{\"text\":\"bí mật\"}},{\"type\":\"direct\",\"workspace\":null},{\"type\":\"bot\"}],\"next_cursor\":null}");
        Assert.Equal([("205", "Nhóm A")], ws.Select(w => (w.Id, w.Name)));
        Assert.False(paged);
        Assert.True(HrmEmployeeClient.ParseWorkspaces("{\"data\":[],\"next_cursor\":\"abc\"}").Paged);
        var (items, last, total) = HrmEmployeeClient.ParseWorkspaceTasks("{\"data\":{\"items\":[{\"id\":336,\"code\":\"T1\",\"title\":\"Việc\",\"status\":4,\"status_text\":\"Đang thực hiện\",\"assignee\":{\"id\":2061,\"name\":\"Đoàn Việt Anh\"},\"creator\":{\"name\":\"Vũ Văn Nhật\"},\"start_date\":\"2026-12-02\",\"due_date\":\"2026-12-31\",\"due_time\":\"17:30\"}],\"meta\":{\"last_page\":3,\"total\":120}}}");
        var t = Assert.Single(items);
        Assert.Equal(("2061", new DateOnly(2026, 12, 31), 3, 120), (t.AssigneeHrmId, t.DueDate, last, total));
        Assert.True(HrmEmployeeClient.ParseHasTasksTab("{\"data\":{\"enabled_tabs\":[\"tasks\",\"issues\"]}}"));
        Assert.False(HrmEmployeeClient.ParseHasTasksTab("{\"data\":{\"enabled_tabs\":[]}}"));
    }

    [Fact]
    public async Task Group_import_reads_tasks_per_group_never_messages_skips_a_forbidden_group_and_keeps_fields_it_does_not_have()
    {
        SeedSys(); var urls = new List<string>();
        using (var c = _db.NewContext()) { c.HrmTasks.Add(new HrmTask { HrmTaskId = "756", Code = "OLD", TaskType = "Nhiệm vụ cụ thể", EstimatedHours = 4, FirstSeenAt = DateTime.UtcNow, LastSeenAt = DateTime.UtcNow }); c.SaveChanges(); }
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.UseSetting("Credentials:Key", "k"); b.UseSetting("HrmIntegration:BaseUrl", "https://hrm.example.test"); b.UseSetting("HrmIntegration:Token", "t-0123456789");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                s.AddHttpClient("hrm").ConfigurePrimaryHttpMessageHandler(() => new StubRes(r =>
                {
                    var p = r.RequestUri!.AbsolutePath; urls.Add(p);
                    if (p.EndsWith("/chat/conversations")) return (HttpStatusCode.OK, "{\"data\":[{\"type\":\"space\",\"workspace\":{\"id\":205,\"name\":\"Nhóm A\"}},{\"type\":\"space\",\"workspace\":{\"id\":206,\"name\":\"Nhóm B\"}},{\"type\":\"space\",\"workspace\":{\"id\":207,\"name\":\"Nhóm C\"}},{\"type\":\"direct\"}],\"next_cursor\":null}");
                    if (p.EndsWith("/workspaces/206")) return (HttpStatusCode.Forbidden, "{}");
                    if (p.EndsWith("/workspaces/207")) return (HttpStatusCode.OK, "{\"data\":{\"enabled_tabs\":[]}}");
                    if (p.EndsWith("/workspaces/205")) return (HttpStatusCode.OK, "{\"data\":{\"enabled_tabs\":[\"tasks\"]}}");
                    return (HttpStatusCode.OK, "{\"data\":{\"items\":[{\"id\":756,\"code\":\"ETEK.TASK.NB.26.0183\",\"title\":\"Việc A\",\"status\":4,\"status_text\":\"Đang thực hiện\",\"assignee\":{\"id\":1783,\"name\":\"Ngô Hanh Hà\"},\"due_date\":\"2026-12-26\"},{\"id\":900,\"code\":\"T9\",\"title\":\"Việc mới\",\"status\":3,\"assignee\":{\"id\":2061,\"name\":\"Đoàn Việt Anh\"},\"due_date\":\"2026-12-31\"}],\"meta\":{\"last_page\":1,\"total\":2}}}");
                }));
            });
        });
        var http = f.CreateClient();
        var r = await (await http.SendAsync(Post("/api/hrm/workspaces/import"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((3, 1, 1, 2, 1, 1), (r.GetProperty("workspaces").GetInt32(), r.GetProperty("withTasks").GetInt32(), r.GetProperty("skipped").GetInt32(), r.GetProperty("fetched").GetInt32(), r.GetProperty("added").GetInt32(), r.GetProperty("updated").GetInt32()));
        Assert.True(r.GetProperty("complete").GetBoolean());
        Assert.DoesNotContain(urls, u => u.Contains("messages") || u.Contains("members"));
        Assert.DoesNotContain(urls, u => u.EndsWith("/workspaces/207/tasks"));   // no tasks tab: not asked
        using var c2 = _db.NewContext();
        var kept = c2.HrmTasks.Single(t => t.HrmTaskId == "756");
        Assert.Equal(("Nhóm A", "Nhiệm vụ cụ thể", 4m, "1783"), (kept.WorkspaceName, kept.TaskType, kept.EstimatedHours, kept.AssigneeHrmId));
        Assert.Equal(new DateOnly(2026, 12, 31), c2.HrmTasks.Single(t => t.HrmTaskId == "900").DueDate);
    }
}
