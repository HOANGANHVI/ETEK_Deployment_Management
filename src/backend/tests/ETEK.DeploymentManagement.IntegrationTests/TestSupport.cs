using System.Net;
using System.Text;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Fake credentials: obviously fake and unique so tests can assert they never leak.</summary>
public static class Fake
{
    public const string Password = "pw-FAKE-do-not-leak-7731";
    public const string Secret = "secret-FAKE-do-not-leak-9912";
    public const string Token = "tok-FAKE-do-not-leak-5540";
    public const string DepartmentId = "dep-test-0001";
    public const string SbuId = "sbu-test-0001";

    public static SysIntegrationOptions Options(Action<SysIntegrationOptions>? tweak = null)
    {
        var o = new SysIntegrationOptions
        {
            BaseUrl = "https://sys.invalid", Enabled = true, Username = "user-FAKE", Password = Password, ClientSecret = Secret,
            DepartmentId = DepartmentId, SbuId = SbuId, RetryBaseDelayMs = 1, MaxRetries = 3,
        };
        tweak?.Invoke(o);
        return o;
    }
}

public sealed class FixedClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

public sealed record RecordedRequest(string Method, string Path, string? ContentType, string Body, string? Authorization, string Query = "");

/// <summary>In-memory HTTP handler: NO real network is ever touched by automated tests.</summary>
public sealed class FakeSysHandler : HttpMessageHandler
{
    public List<RecordedRequest> Requests { get; } = [];
    public int TokenCalls => Requests.Count(r => r.Path == "/token");
    public IEnumerable<RecordedRequest> ApiCalls => Requests.Where(r => r.Path != "/token");

    /// <summary>Maps a path to a responder. Responder receives the 1-based call number for that path.</summary>
    public Dictionary<string, Func<int, HttpResponseMessage>> Routes { get; } = new();
    private readonly Dictionary<string, int> _counts = new();

    public FakeSysHandler()
    {
        Routes["/token"] = n => Json($$"""{"access_token":"{{Fake.Token}}-{{n}}","expires_in":3600,"token_type":"bearer"}""");
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage List(string key, params string[] itemsJson) => Json($$"""{"{{key}}":[{{string.Join(",", itemsJson)}}]}""");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Requests.Add(new(request.Method.Method, path, request.Content?.Headers.ContentType?.MediaType, body,
            request.Headers.Authorization is { } a ? $"{a.Scheme} {a.Parameter}" : null, request.RequestUri.Query));
        _counts[path] = _counts.GetValueOrDefault(path) + 1;
        if (!Routes.TryGetValue(path, out var responder)) return new HttpResponseMessage(HttpStatusCode.NotFound);
        return responder(_counts[path]);
    }
}

public sealed class CapturingLogger<T> : ILogger<T>
{
    public List<string> Lines { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lines.Add(formatter(state, exception) + (exception?.ToString() ?? ""));
}

/// <summary>Real SysTokenProvider + SysReadClient wired to a fake handler.</summary>
public sealed class ClientHarness
{
    public FakeSysHandler Handler { get; } = new();
    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
    public CapturingLogger<SysReadClient> Log { get; } = new();
    public SysReadClient Client { get; }
    public SysTokenProvider Tokens { get; }

    public ClientHarness(Action<SysIntegrationOptions>? tweak = null)
    {
        var opts = Microsoft.Extensions.Options.Options.Create(Fake.Options(tweak));
        var http = new HttpClient(Handler) { BaseAddress = new Uri("https://sys.invalid") };
        Tokens = new SysTokenProvider(http, opts, Clock);
        Client = new SysReadClient(http, Tokens, opts, Clock, Log);
    }
}

/// <summary>Scripted ISysReadClient for sync-logic tests.</summary>
public sealed class ScriptedClient : ISysReadClient
{
    public int PageSize { get; set; } = 2;
    public Func<string, int, SysPage> Pages { get; set; } = (_, p) => new SysPage([], p, 2);
    public Func<string, IReadOnlyList<JsonElement>> Plans { get; set; } = _ => [];
    public Func<int, IReadOnlyList<JsonElement>> Employees { get; set; } = _ => [];
    public Func<IReadOnlyList<JsonElement>> Groups { get; set; } = () => [];
    public Func<string, IReadOnlyList<JsonElement>> ProjectEmployees { get; set; } = _ => [];
    public Func<string, JsonElement> GroupMembers { get; set; } = id => Obj($$"""{"EmployeeGroupId":"{{id}}","Employees":[]}""");
    public int EmployeeYearRequested;
    public int Calls;

    public Task<SysPage> SearchProjectsAsync(int n, CancellationToken ct) => Task.FromResult(Hit("project", n));
    public Task<SysPage> SearchSolutionsAsync(int n, CancellationToken ct) => Task.FromResult(Hit("solution", n));
    public Task<SysPage> SearchCustomerRequirementsAsync(int n, CancellationToken ct) => Task.FromResult(Hit("customer_requirement", n));
    public Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct)
    { Interlocked.Increment(ref Calls); EmployeeYearRequested = year; return Task.FromResult(Employees(year)); }

    public Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct)
    { Interlocked.Increment(ref Calls); return Task.FromResult(Groups()); }

    public Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct)
    { Interlocked.Increment(ref Calls); return Task.FromResult(GroupMembers(groupId)); }

    public Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct)
    { Interlocked.Increment(ref Calls); return Task.FromResult(ProjectEmployees(projectId)); }

    public Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string id, CancellationToken ct)
    { Interlocked.Increment(ref Calls); return Task.FromResult(Plans(id)); }

    private SysPage Hit(string ds, int n) { Interlocked.Increment(ref Calls); return Pages(ds, n); }

    public static JsonElement Obj(string json) => JsonDocument.Parse(json).RootElement.Clone();
    public static JsonElement Rec(string id, string name = "n") => Obj($$"""{"Id":"{{id}}","Code":"C-{{id}}","Name":"{{name}}"}""");
}

/// <summary>Shared in-memory SQLite database (relational behaviour: unique index, FK) for sync/API tests.</summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    public TestDb() { _conn.Open(); using var c = NewContext(); c.Database.EnsureCreated(); }
    public AppDbContext NewContext() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
    public SqliteConnection Connection => _conn;
    public void Dispose() => _conn.Dispose();
}
