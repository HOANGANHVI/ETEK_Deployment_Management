using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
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
}
