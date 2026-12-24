using System.Net;
using System.Reflection;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>HTTP-mock tests of the read-only SYS client. No live SYS call is made anywhere in this file.</summary>
public class SysClientTests
{
    // Key sets copied from ETEK_SYS_API_Integration_Spec_v1.0.0/docs/02_API_REQUEST_CONTRACTS.md
    private static readonly string[] ProjectKeys =
    [
        "page", "PageSize", "totalItems", "PageNumber", "OrderBy", "OrderType", "Id", "Name", "Code", "SBUId", "DepartmentId",
        "DateFrom", "DateTo", "Status", "Note", "search", "CustomerTypeId", "DateToV", "DateFromV", "CreateDate", "Type",
        "ProjectErrorStatus", "EmployeeGroupId", "SaleGroupId", "ListId", "ReportError", "FavoriteStatus", "CustomerName",
        "IdPhongKinhDoanh", "StatusReality", "PaymentStatus", "DocumentStatus", "ErrorStatus",
    ];
    private static readonly string[] SolutionKeys =
    [
        "PageSize", "totalItems", "PageNumber", "OrderBy", "OrderType", "Code", "Name", "ProjectId", "DateToV", "DateFromV", "SBUId",
        "DepartmentId", "Status", "totalenoughData", "totalStatus", "totalisenoughData", "TrangThaiDuyetDuToan", "TrangThaiDuyetTaiLieu",
        "StatusLate", "DepartmentRequestId", "PetitionerId", "NgayBatDauDateToV", "NgayBatDauDateFromV", "NgayHoanThanhDuKienDateToV",
        "NgayHoanThanhDuKienDateFromV", "NgayCanGiaiPhapDateToV", "NgayCanGiaiPhapDateFromV", "TrangThaiGP", "ActualDateTo", "ActualDateFrom",
        "NgayBatDauDateTo", "NgayBatDauDateFrom", "NgayHoanThanhDuKienDateTo", "NgayHoanThanhDuKienDateFrom", "NgayCanGiaiPhapDateTo",
        "NgayCanGiaiPhapDateFrom",
    ];
    private static readonly string[] PlanKeys =
    [
        "ProjectId", "Date", "SbuId", "DepartmentId", "EmployeeCode", "DateToV", "DateFromV", "DateStartV", "DateEndV", "ModuleCode",
        "ModuleContactCode", "StartDateStatus", "DoneRatio", "Status", "ContractStartDateToV", "ContractStartDateFromV", "ContractDueDateToV",
        "ContractDueDateFromV", "PlanStartDateToV", "PlanStartDateFromV", "PlanDueDateToV", "PlanDueDateFromV", "EmployeeId", "WorkProgress",
        "StageId", "ImplementingAgenciesCode", "WorkClassify", "PlanStatus", "WorkStatus", "DateFrom", "DateTo", "DoneType", "Done",
        "DateStart", "DateEnd", "ContractStartDate", "ContractDueDate", "PlanStartDate", "PlanDueDate",
    ];

    private static JsonElement Body(RecordedRequest r) => JsonDocument.Parse(r.Body).RootElement;
    private static string[] Keys(JsonElement e) => e.EnumerateObject().Select(p => p.Name).ToArray();

    // ---------- authentication ----------
    [Fact]
    public async Task Token_request_is_form_urlencoded_with_captured_fields()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);

        var t = Assert.Single(h.Handler.Requests, r => r.Path == "/token");
        Assert.Equal("POST", t.Method);
        Assert.Equal("application/x-www-form-urlencoded", t.ContentType);
        var form = System.Web.HttpUtility.ParseQueryString(t.Body);
        Assert.Equal("password", form["grant_type"]);
        Assert.Equal("QLTK_Web", form["client_id"]);
        Assert.Equal("user-FAKE", form["username"]);
        Assert.Equal(Fake.Password, form["password"]);
        Assert.Equal(Fake.Secret, form["client_secret"]);
    }

    [Fact]
    public async Task Empty_client_secret_is_omitted_from_the_token_request_and_is_not_a_missing_setting()
    {
        var h = new ClientHarness(o => o.ClientSecret = "");
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);
        var form = System.Web.HttpUtility.ParseQueryString(Assert.Single(h.Handler.Requests, r => r.Path == "/token").Body);
        Assert.Null(form["client_secret"]);
        Assert.Equal("password", form["grant_type"]);
    }

    [Fact]
    public async Task Bearer_token_is_attached_and_cached_across_calls()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);
        await h.Client.SearchProjectsAsync(2, default);
        Assert.Equal(1, h.Handler.TokenCalls);
        Assert.All(h.Handler.ApiCalls, r => Assert.Equal($"Bearer {Fake.Token}-1", r.Authorization));
    }

    [Fact]
    public async Task Expired_token_is_refreshed_before_use()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);
        h.Clock.UtcNow = h.Clock.UtcNow.AddHours(2);
        await h.Client.SearchProjectsAsync(1, default);
        Assert.Equal(2, h.Handler.TokenCalls);
    }

    [Fact]
    public async Task Single_401_refreshes_token_once_and_succeeds()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = n => n == 1
            ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : FakeSysHandler.List("ListResult", """{"Id":"p1"}""");
        var page = await h.Client.SearchProjectsAsync(1, default);
        Assert.Single(page.Items);
        Assert.Equal(2, h.Handler.TokenCalls);
        Assert.Equal($"Bearer {Fake.Token}-2", h.Handler.ApiCalls.Last().Authorization);
    }

    [Fact]
    public async Task Repeated_401_stops_after_one_refresh_no_infinite_loop()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.AuthFailed, ex.Code);
        Assert.Equal(2, h.Handler.ApiCalls.Count());
        Assert.Equal(2, h.Handler.TokenCalls);
    }

    [Fact]
    public async Task Token_endpoint_failure_is_AuthFailed_and_leaks_no_secret()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/token"] = _ => FakeSysHandler.Json($$"""{"error":"invalid_grant","detail":"{{Fake.Password}}"}""", HttpStatusCode.BadRequest);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.AuthFailed, ex.Code);
        Assert.Empty(h.Handler.ApiCalls);
        AssertNoSecrets(ex.ToString());
    }

    [Fact]
    public async Task Token_response_without_access_token_is_a_visible_contract_error()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/token"] = _ => FakeSysHandler.Json("""{"unexpected":"shape"}""");
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.Contract, ex.Code);
    }

    // ---------- request contracts ----------
    [Fact]
    public async Task Project_body_matches_captured_contract_exactly()
    {
        var h = new ClientHarness(o => o.ProjectPageSize = 100);
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(3, default);

        var req = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal("POST", req.Method);
        Assert.Equal("application/json", req.ContentType);
        var b = Body(req);
        Assert.Equal(ProjectKeys.OrderBy(x => x), Keys(b).OrderBy(x => x));
        Assert.Equal(3, b.GetProperty("PageNumber").GetInt32());
        Assert.Equal(3, b.GetProperty("page").GetInt32());
        Assert.Equal(100, b.GetProperty("PageSize").GetInt32());
        Assert.Equal(Fake.DepartmentId, b.GetProperty("DepartmentId").GetString());
        Assert.Equal(JsonValueKind.Null, b.GetProperty("SBUId").ValueKind);   // captured as null for projects
        Assert.Equal("CreateDate", b.GetProperty("OrderBy").GetString());
        Assert.Equal(JsonValueKind.Array, b.GetProperty("Status").ValueKind);
    }

    [Theory]
    [InlineData("/api/Solution/SearchSolution", 300, 150)]
    [InlineData("/api/customer-requirement/search", 500, 350)]
    public async Task Solution_and_requirement_bodies_match_captured_contract(string path, int pageSize, int totalItems)
    {
        var h = new ClientHarness();
        h.Handler.Routes[path] = _ => FakeSysHandler.List("ListResult");
        if (path.Contains("Solution")) await h.Client.SearchSolutionsAsync(2, default);
        else await h.Client.SearchCustomerRequirementsAsync(2, default);

        var b = Body(Assert.Single(h.Handler.ApiCalls, r => r.Path == path));
        Assert.Equal(SolutionKeys.OrderBy(x => x), Keys(b).OrderBy(x => x));
        Assert.Equal(pageSize, b.GetProperty("PageSize").GetInt32());
        Assert.Equal(totalItems, b.GetProperty("totalItems").GetInt32());
        Assert.Equal(2, b.GetProperty("PageNumber").GetInt32());
        Assert.Equal("Code", b.GetProperty("OrderBy").GetString());
        Assert.Equal(Fake.SbuId, b.GetProperty("SBUId").GetString());
        Assert.Equal(Fake.DepartmentId, b.GetProperty("DepartmentId").GetString());
    }

    [Fact]
    public async Task Plan_body_uses_dynamic_project_id_and_current_date_and_no_undefined_placeholders()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/ScheduleDA/GetListPlanByProjectId"] = _ => FakeSysHandler.List("listResult", """{"PlanName":"x"}""");
        var items = await h.Client.GetPlanItemsByProjectAsync("proj-123", default);

        Assert.Single(items);
        var raw = Assert.Single(h.Handler.ApiCalls).Body;
        var b = JsonDocument.Parse(raw).RootElement;
        Assert.Equal(PlanKeys.OrderBy(x => x), Keys(b).OrderBy(x => x));
        Assert.Equal("proj-123", b.GetProperty("ProjectId").GetString());
        Assert.Equal("2026-12-02T03:00:00.000Z", b.GetProperty("Date").GetString());   // from the clock, not the workflow's 2026-04-29 sample
        Assert.DoesNotContain("2026-04-29", raw);
        Assert.DoesNotContain("undefined", raw);
    }

    // ---------- responses ----------
    [Theory]
    [InlineData("ListResult")]
    [InlineData("listResult")]
    public async Task List_envelope_casing_is_tolerated(string key)
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.List(key, """{"Id":"a"}""", """{"Id":"b"}""");
        Assert.Equal(2, (await h.Client.SearchProjectsAsync(1, default)).Items.Count);
    }

    [Theory]
    [InlineData("""{"Data":[]}""")]
    [InlineData("""{"ListResult":null}""")]
    [InlineData("""[]""")]
    [InlineData("not json")]
    public async Task Unexpected_response_shape_is_a_visible_contract_error_not_an_empty_list(string body)
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.Json(body);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.Contract, ex.Code);
    }

    [Fact]
    public async Task Non_transient_http_error_is_not_retried()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => new HttpResponseMessage(HttpStatusCode.BadRequest);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.HttpError, ex.Code);
        Assert.Single(h.Handler.ApiCalls);
    }

    // ---------- bounded retry ----------
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Transient_status_is_retried_then_succeeds(HttpStatusCode code)
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = n => n < 3 ? new HttpResponseMessage(code) : FakeSysHandler.List("ListResult", """{"Id":"a"}""");
        Assert.Single((await h.Client.SearchProjectsAsync(1, default)).Items);
        Assert.Equal(3, h.Handler.ApiCalls.Count());
    }

    [Fact]
    public async Task Retry_is_bounded_by_MaxRetries()
    {
        var h = new ClientHarness(o => o.MaxRetries = 2);
        h.Handler.Routes["/api/Project/SearchProject"] = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.Transient, ex.Code);
        Assert.Equal(3, h.Handler.ApiCalls.Count());   // 1 attempt + 2 retries, then stop
    }

    [Fact]
    public async Task Network_failure_is_retried_and_then_reported()
    {
        var h = new ClientHarness(o => o.MaxRetries = 1);
        h.Handler.Routes["/api/Project/SearchProject"] = _ => throw new HttpRequestException("boom");
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.Transient, ex.Code);
        Assert.Equal(2, h.Handler.ApiCalls.Count());
    }

    // ---------- configuration gates ----------
    [Fact]
    public async Task Disabled_integration_makes_no_http_call()
    {
        var h = new ClientHarness(o => o.Enabled = false);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.Disabled, ex.Code);
        Assert.Empty(h.Handler.Requests);
    }

    [Fact]
    public async Task Missing_credentials_report_setting_names_only_and_make_no_http_call()
    {
        var h = new ClientHarness(o => { o.Password = ""; o.DepartmentId = ""; });
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.NotConfigured, ex.Code);
        Assert.Contains("SysIntegration__Password", ex.Message);
        Assert.Contains("SysIntegration__DepartmentId", ex.Message);
        Assert.Empty(h.Handler.Requests);
    }

    // ---------- read-only enforcement ----------
    [Fact]
    public async Task Every_request_is_a_POST_to_an_allow_listed_read_endpoint()
    {
        var h = new ClientHarness();
        foreach (var p in SysReadClient.AllowedPaths) h.Handler.Routes[p] = _ => FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);
        await h.Client.SearchSolutionsAsync(1, default);
        await h.Client.SearchCustomerRequirementsAsync(1, default);
        await h.Client.GetPlanItemsByProjectAsync("p", default);

        Assert.Equal(4, h.Handler.ApiCalls.Count());
        Assert.All(h.Handler.Requests, r => Assert.Equal("POST", r.Method));
        Assert.All(h.Handler.ApiCalls, r => Assert.Contains(r.Path, SysReadClient.AllowedPaths));
    }

    [Fact]
    public async Task The_payment_read_posts_to_the_allowed_path_with_the_project_id_and_refuses_a_bad_id()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Payment/SearchPaymentModel"] = _ => FakeSysHandler.Json("""{"PaymentModels":[{"Name":"Tạm ứng","PlanAmount":1}],"TotalPlanAmount":1,"ActualPlanAmount":0}""");
        var r = await h.Client.GetProjectPaymentsAsync("dbdf7583-a6ab-4721-93e7-dce27ed2a086", default);
        Assert.Equal(1, r!.Value.GetProperty("PaymentModels").GetArrayLength());
        var req = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal("POST", req.Method);
        Assert.Contains("projectId=dbdf7583-a6ab-4721-93e7-dce27ed2a086", req.Query);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Client.GetProjectPaymentsAsync("../x", default));
    }

    [Fact]
    public async Task The_funnel_read_sends_the_dashboard_body_and_reads_ListYCKH_with_its_TotalItem()
    {
        var h = new ClientHarness(o => o.DepartmentId = "dept-1");
        h.Handler.Routes["/api/reportsalegroup/GetChiTiet"] = _ => FakeSysHandler.Json("""{"TotalItem":141,"ListYCKH":[{"Id":"y1","Code":"YC.1","StepIndex":6,"GiaTri":5}],"ListDuAn":[]}""");
        var page = await h.Client.SearchFunnelYckhAsync(2, default);
        Assert.Equal((1, 141, 2), (page.Items.Count, page.TotalItems, page.PageNumber));
        var req = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal("POST", req.Method);
        var b = JsonDocument.Parse(req.Body).RootElement;
        Assert.Equal(("dept-1", "PIPELINE_ALL", 2, 20), (b.GetProperty("SolutionDepartmentId").GetString(), b.GetProperty("RowType").GetString(), b.GetProperty("PageNumber").GetInt32(), b.GetProperty("PageSize").GetInt32()));
        Assert.Equal(2026, b.GetProperty("Year").GetInt32());   // current year in Asia/Ho_Chi_Minh
    }

    [Fact]
    public void Allow_list_contains_only_search_and_read_endpoints()
    {
        Assert.Equal(7, SysReadClient.AllowedPaths.Count);
        Assert.Contains("/api/reportsalegroup/GetChiTiet", SysReadClient.AllowedPaths);   // dashboard report read (D-027)
        Assert.Contains("/api/ComboboxCommon/EmployeeGroup", SysReadClient.AllowedPaths);   // PO-pointed read; group MEMBER endpoints are NOT allowed
        var forbidden = new[] { "create", "update", "delete", "save", "assign", "approve", "close", "insert", "remove", "add" };
        Assert.All(SysReadClient.AllowedPaths, p => Assert.DoesNotContain(forbidden, f => p.Contains(f, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Client_interface_exposes_only_read_methods_and_no_generic_send()
    {
        var names = typeof(ISysReadClient).GetMethods().Select(m => m.Name).ToList();
        Assert.All(names, n => Assert.True(n.StartsWith("Search") || n.StartsWith("Get"), $"Unexpected method {n}"));

        var publicNames = typeof(SysReadClient).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => m.Name);
        var write = new[] { "Send", "Post", "Put", "Patch", "Delete", "Create", "Update", "Save", "Assign", "Approve", "Close" };
        Assert.All(publicNames, n => Assert.DoesNotContain(write, w => n.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    // ---------- secret hygiene ----------
    [Fact]
    public async Task Logs_never_contain_token_password_or_client_secret_even_during_retries()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = n => n < 3 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : FakeSysHandler.List("ListResult");
        await h.Client.SearchProjectsAsync(1, default);
        Assert.NotEmpty(h.Log.Lines);
        AssertNoSecrets(string.Join("\n", h.Log.Lines));
    }

    private static void AssertNoSecrets(string text)
    {
        Assert.DoesNotContain(Fake.Password, text);
        Assert.DoesNotContain(Fake.Secret, text);
        Assert.DoesNotContain(Fake.Token, text);
    }
}
