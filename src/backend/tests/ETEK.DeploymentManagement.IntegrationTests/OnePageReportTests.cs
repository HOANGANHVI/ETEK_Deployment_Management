using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sheets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

public sealed class OnePageReportTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(ISheetSource? sheets = null)
    {
        using (var c = _db.NewContext())
        {
            var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
            SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
            c.SysRecords.AddRange(
                R("solution", "s1", """{"Id":"s1","Code":"X.GP.2026.0001","Name":"=1+1 <done>","Status":6,"PlanDueDate":"2026-01-10T00:00:00","ActualDueDate":"2026-01-09T00:00:00"}"""),
                R("solution", "s2", """{"Id":"s2","Code":"X.GP.2026.0002","Name":"Late","Status":1,"PlanDueDate":"2026-01-10T00:00:00"}"""),
                R("solution", "s3", """{"Id":"s3","Code":"X.GP.2025.0003","Name":"Other year","Status":1,"PlanDueDate":"2025-01-10T00:00:00"}"""),
                R("customer_requirement", "r1", """{"Id":"r1","CreateDate":"2026-02-01T00:00:00","DepartmentReceive":"d1","DepartmentReceiveName":"PHÒNG TRIỂN KHAI DỰ ÁN CÔNG NGHIỆP VÀ DÂN SINH","DepartmentRequestName":"KD 1","ListSolution":[{"IsChosen":true}],"ListQuotation":[{"IsChotBG":0},{"IsChotBG":1}]}"""),
                R("customer_requirement", "r2", """{"Id":"r2","CreateDate":"2026-02-01T00:00:00","DepartmentReceive":"d2","DepartmentReceiveName":"TRIỂN KHAI DỰ ÁN ĐÀO TẠO VÀ DÂN SINH","DepartmentRequestName":"KD 1","ListSolution":[]}"""),
                R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","SaleNoVAT":2000000000,"PhongKinhDoanName":"KD 1"}"""));
            c.SaveChanges();
        }
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("Database:MigrateOnStartup", "false");
            b.UseSetting("Access:AllowAnonymousRead", "true");
            b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
                if (sheets is not null) { s.RemoveAll<ISheetSource>(); s.AddSingleton(sheets); } });
        });
    }

    private static string Kpi(JsonElement section, string label) =>
        section.GetProperty("kpis").EnumerateArray().Single(k => k.GetProperty("label").GetString() == label).GetProperty("value").GetString()!;

    [Fact]
    public async Task Figures_come_from_the_mirror_for_the_chosen_year_and_receiving_units()
    {
        using var f = Factory(); var c = f.CreateClient();
        var r = await c.GetFromJsonAsync<JsonElement>("/api/sys/report/one-page?year=2026");
        var s = r.GetProperty("sections");
        Assert.Equal("Chưa có nguồn", Kpi(s[0], "Doanh thu ghi nhận"));
        Assert.Equal(("2", "1", "1"), (Kpi(s[1], "Tổng số GP"), Kpi(s[1], "Hoàn thành"), Kpi(s[1], "Trễ")));   // status 6 with an actual date is done
        Assert.Equal(("1", "1"), (Kpi(s[2], "Tổng số YCKH"), Kpi(s[2], "Đã chốt GP")));   // only the deployment unit by default
        Assert.Equal(("1", "1"), (Kpi(s[2], "Đã có BG"), Kpi(s[2], "Đã chốt BG")));
        var funnel = s[2].GetProperty("charts")[0];
        Assert.Equal("funnel", funnel.GetProperty("kind").GetString());
        Assert.All(Enumerable.Range(0, 3), i => Assert.Contains(s[i].GetProperty("charts").EnumerateArray(), x => x.GetProperty("kind").GetString() == "donut"));
        Assert.Equal(5, funnel.GetProperty("rows").GetArrayLength());
        var both = await c.GetFromJsonAsync<JsonElement>("/api/sys/report/one-page?year=2026&receive=d1&receive=d2");
        Assert.Equal("2", Kpi(both.GetProperty("sections")[2], "Tổng số YCKH"));
    }

    [Fact]
    public async Task The_value_funnel_places_late_solutions_on_the_step_of_their_requirement_and_flags_the_closing_steps()
    {
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        using (var c = _db.NewContext())
        {
            SysRecord R(string ds, string id, string json, DateTime seen) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = seen, LastChangedAt = t };
            var now = DateTime.UtcNow;
            c.SysRecords.AddRange(
                R("yckh_funnel", "y1", """{"Id":"y1","Code":"YC.1","CustomerName":"Khách A","StepIndex":6,"GiaTri":3000000000}""", now),
                R("yckh_funnel", "y2", """{"Id":"y2","Code":"YC.2","CustomerName":"Khách B","StepIndex":2,"GiaTri":1000000000}""", now),
                R("yckh_funnel", "y3", """{"Id":"y3","Code":"YC.3","CustomerName":"Khách C","StepIndex":7,"GiaTri":9000000000}""", now.AddDays(-3)),   // no longer returned by SYS
                R("solution", "g1", """{"Id":"g1","Code":"X.GP.2026.0101","Name":"Trễ ở bước 6","Status":1,"PlanDueDate":"2026-01-10T00:00:00","CustomerRequirementId":"y1"}""", t),
                R("solution", "g2", """{"Id":"g2","Code":"X.GP.2026.0102","Name":"Trễ ở bước 2","Status":1,"PlanDueDate":"2026-01-10T00:00:00","CustomerRequirementId":"y2"}""", t),
                R("solution", "g3", """{"Id":"g3","Code":"X.GP.2026.0103","Name":"Còn hạn","Status":1,"PlanDueDate":"2099-01-10T00:00:00","CustomerRequirementId":"y1"}""", t),
                R("solution", "g4", """{"Id":"g4","Code":"X.GP.2026.0104","Name":"Của YCKH cũ","Status":1,"PlanDueDate":"2026-01-10T00:00:00","CustomerRequirementId":"y3"}""", t));
            c.SaveChanges();
        }
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
        });
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/report/one-page");
        var sec = r.GetProperty("sections").EnumerateArray().Single(x => x.GetProperty("title").GetString()!.StartsWith("PHỄU GIÁ TRỊ YCKH", StringComparison.Ordinal));
        Assert.Equal(("2", "4,00", "1"), (Kpi(sec, "Tổng số YCKH (phễu)"), Kpi(sec, "Tổng giá trị (tỷ VNĐ)"), Kpi(sec, "GP trễ ở bước chốt (5–7)")));
        Assert.Equal("2", Kpi(sec, "GP trễ (thuộc YCKH trong phễu)"));   // g1 and g2; the requirement SYS stopped returning is left out
        var charts = sec.GetProperty("charts").EnumerateArray().ToList();
        Assert.Equal(["funnel", "funnel", "stacked"], charts.Select(x => x.GetProperty("kind").GetString()));
        // a step is a share of the total (each requirement sits on one step), never a conversion of the previous step: y1 at step 6 and y2 at step 2 are 50% each
        Assert.Equal((50.0, 50.0), (charts[0].GetProperty("rows")[6].GetProperty("values")[1].GetDouble(), charts[0].GetProperty("rows")[2].GetProperty("values")[1].GetDouble()));
        Assert.Equal(75.0, charts[1].GetProperty("rows")[6].GetProperty("values")[1].GetDouble());   // 3 of 4 tỷ
        var byStep = sec.GetProperty("tables")[0].GetProperty("rows").EnumerateArray().Select(x => x.EnumerateArray().Select(c => c.GetString()).ToList()).ToList();
        Assert.Equal(8, byStep.Count);
        Assert.Equal("NGUY HIỂM", byStep[6][6]);   // late solution on step 6
        Assert.Equal("Chú ý", byStep[2][6]);       // late solution on step 2 is not a closing step
        Assert.Equal("Ổn", byStep[7][6]);
        var late = sec.GetProperty("tables")[1].GetProperty("rows").EnumerateArray().Select(x => x.EnumerateArray().Select(c => c.GetString()).ToList()).ToList();
        Assert.Equal(["X.GP.2026.0101", "X.GP.2026.0102"], late.Select(x => x[2]));   // closing steps first
        Assert.Equal(("NGUY HIỂM", "Chú ý"), (late[0][9], late[1][9]));
    }

    private sealed class FakeSheets(Dictionary<SheetKind, string> csv) : ISheetSource
    {
        public Task<SheetResult> ReadAsync(SheetKind kind, CancellationToken ct) =>
            Task.FromResult(csv.TryGetValue(kind, out var text) ? new SheetResult(true, SheetCsv.Parse(text)) : SheetResult.NotConfigured);
    }

    [Fact]
    public void Csv_keeps_commas_quotes_and_line_breaks_inside_quoted_cells()
    {
        var rows = SheetCsv.Parse("a,\"x, \"\"y\"\"\nz\",c\r\n1,2,3\r\n");
        Assert.Equal(2, rows.Count);
        Assert.Equal(["a", "x, \"y\"\nz", "c"], rows[0]);
        Assert.Equal(1000.0, ManualSheets.Number("  1,000 "));
        Assert.Equal(0, ManualSheets.Number("#N/A"));
    }

    [Fact]
    public async Task Revenue_stages_causes_and_issues_come_from_the_sheets_while_the_project_list_stays_SYS()
    {
        var csv = new Dictionary<SheetKind, string>
        {
            [SheetKind.Projects] = "STT,Mã GP,NĂM,MÃ DA,TÊN DA, GIÁ TRỊ , DOANH SỐ , DOANH THU , TRẠNG THÁI , Tiến độ ,Số ngày chậm,, PIC \n,,,,,,2026,2026,,,, Phòng KD ,\n1,,2026,P-1,One,\"1,000\",,\" 2,500,000,000 \", Lắp đặt , Chậm ,7,P13, A \n2,,2026,P-2,Two,,,#N/A, Đóng ,#N/A,,P45, B ",
            [SheetKind.Late] = "STT,MÃ GP,TÊN GP,PIC,NHÓM,NGUYÊN NHÂN,HÀNH ĐỘNG\n,X.GP.2026.0002,Late,A,1,Chờ nhà cung cấp,Gọi lại thứ Hai",
            [SheetKind.Issues] = "Tiêu đề\nSTT,MÃ DA,TÊN DA,Giai đoạn,Vấn đề khó khăn ảnh hưởng đến tiến độ,Phương án đề xuất ( nếu có ),Kế hoạch,Tình trạng\n1,P-1,One,Lắp đặt,\"Thiếu mặt bằng\nthi công\",Đẩy lịch,Tháng 4,Pending",
        };
        using var f = Factory(new FakeSheets(csv));
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/report/one-page?year=2026");
        var s = r.GetProperty("sections");
        Assert.Equal("2.500.000.000 VNĐ", Kpi(s[0], "Doanh thu ghi nhận"));
        var stages = s[0].GetProperty("charts").EnumerateArray().Single(x => x.GetProperty("kind").GetString() == "stages").GetProperty("rows");
        var fit = stages.EnumerateArray().Single(x => x.GetProperty("label").GetString() == "Lắp đặt").GetProperty("values");
        Assert.Equal((1, 1, 7), (fit[0].GetInt32(), fit[1].GetInt32(), fit[2].GetInt32()));
        var late = s[1].GetProperty("tables")[0].GetProperty("rows")[0];
        Assert.Equal("Chờ nhà cung cấp", late[5].GetString());
        Assert.Equal("Gọi lại thứ Hai", late[6].GetString());
        Assert.Equal("Thiếu mặt bằng thi công", s[3].GetProperty("tables")[0].GetProperty("rows")[0][4].GetString());
    }

    [Fact]
    public async Task The_excel_file_is_well_formed_and_never_turns_SYS_text_into_a_formula()
    {
        using var f = Factory();
        var bytes = await f.CreateClient().GetByteArrayAsync("/api/sys/report/one-page.xlsx?year=2026");
        using var zip = new ZipArchive(new MemoryStream(bytes));
        foreach (var e in zip.Entries) { using var st = e.Open(); XDocument.Load(st); }
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var xml = XDocument.Load(sheet);
        Assert.Contains("X.GP.2026.0002", xml.Root!.Value);
        Assert.DoesNotContain(xml.Descendants(), x => x.Name.LocalName == "f");
    }

    [Fact]
    public async Task Revenue_comes_from_SYS_collections_of_projects_started_in_the_year_both_as_actual_collection_and_by_acceptance()
    {
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        string Pay(string id, string models) => "{\"ProjectId\":\"" + id + "\",\"Models\":[" + models + "]}";
        const string Advance = """{"Name":"Tạm ứng","PlanAmount":100000000,"Collected":100000000}""";
        using (var c = _db.NewContext())
        {
            SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
            c.SysRecords.AddRange(
                R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"Xong","SaleNoVAT":1,"DateFrom":"2026-03-01T00:00:00"}"""),
                R("project", "p2", """{"Id":"p2","Code":"P-2","Name":"Chưa nghiệm thu","SaleNoVAT":1,"DateFrom":"2026-05-01T00:00:00"}"""),
                R("project", "p3", """{"Id":"p3","Code":"P-3","Name":"Năm trước","SaleNoVAT":1,"DateFrom":"2025-12-01T00:00:00"}"""),
                R("project", "p4", """{"Id":"p4","Code":"P-4","Name":"Chưa đọc được","SaleNoVAT":1,"DateFrom":"2026-06-01T00:00:00"}"""),
                R("project_payment", "p1", Pay("p1", Advance + """,{"Name":"Thanh toán nghiệm thu/ quyết toán","PlanAmount":50000000,"Collected":50000000}""")),
                R("project_payment", "p2", Pay("p2", Advance + """,{"Name":"Thanh toán nghiệm thu/ quyết toán","PlanAmount":50000000,"Collected":0}""")),
                R("project_payment", "p3", Pay("p3", """{"Name":"Tạm ứng","PlanAmount":999,"Collected":999}""")));
            c.SaveChanges();
        }
        using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing"); b.UseSetting("Database:MigrateOnStartup", "false"); b.UseSetting("Access:AllowAnonymousRead", "true");
            b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
        });
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/report/one-page?year=2026");
        var s = r.GetProperty("sections")[0];
        Assert.Equal("250.000.000 VNĐ", Kpi(s, "Doanh thu ghi nhận (thực thu)"));   // p1 150M + p2 100M; p3 started in 2025 and p4 has no payment record
        Assert.Equal("150.000.000 VNĐ", Kpi(s, "Doanh thu ghi nhận theo nghiệm thu (1 DA)"));   // only p1 has its acceptance milestone collected
        Assert.Contains(r.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("1 dự án bắt đầu năm 2026 chưa đọc được tiến độ thu tiền"));
    }

    [Fact]
    public void The_payment_response_is_stored_slim_with_collected_money_summed_over_the_five_actual_amounts()
    {
        using var d = JsonDocument.Parse("""{"PaymentModels":[{"Id":"x","Name":"Tạm ứng","PlanPaymentDate":"2026-06-01T00:00:00","PlanAmount":100,"PaymentCondition":"secret-ish","ActualPaymentDate1":"2026-05-26T00:00:00","ActualAmount1":40,"ActualPaymentDate2":"2026-06-02T00:00:00","ActualAmount2":10,"ActualAmount3":0}],"TotalPlanAmount":100,"ActualPlanAmount":50}""");
        var json = SysSyncService.SlimPayments("p1", d.RootElement, out var n);
        Assert.Equal(1, n);
        Assert.DoesNotContain("PaymentCondition", json);
        using var o = JsonDocument.Parse(json);
        var m = o.RootElement.GetProperty("Models")[0];
        Assert.Equal((50.0, "2026-06-02T00:00:00", 50.0), (m.GetProperty("Collected").GetDouble(), m.GetProperty("LastPaymentDate").GetString(), o.RootElement.GetProperty("ActualPlanAmount").GetDouble()));
    }
}
