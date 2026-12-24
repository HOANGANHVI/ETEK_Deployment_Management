using System.Globalization;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Domain.Tasks;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sheets;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>
/// The department's weekly "ONE PAGE RP" built only from mirrored SYS data (D-022). What SYS does not give
/// (revenue recognised, yearly targets, project stages, causes/actions, training) is left out or blank, never estimated.
/// </summary>
public sealed class OnePageReportBuilder(AppDbContext db, ISysDataQueries queries, IClock clock, ISheetSource sheets)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private const string NoSales = "(Chưa ghi phòng kinh doanh)";
    /// <summary>The unit this report is for; the workbook counts only requirements this unit receives.</summary>
    public const string ReportDepartment = "PHÒNG TRIỂN KHAI DỰ ÁN CÔNG NGHIỆP VÀ DÂN SINH";
    /// <summary>Department codes used in the project sheet (as labelled in the department's workbook).</summary>
    private static readonly Dictionary<string, string> SalesUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["P10"] = "NGÀNH CÔNG NGHIỆP", ["P35"] = "NGÀNH ĐIỆN TỬ", ["P12"] = "NGÀNH TIÊU DÙNG", ["P13"] = "ETEK PARKING", ["P45"] = "INTRALOGISTICS",
    };

    public async Task<OnePageReport> BuildAsync(int? year, IReadOnlyCollection<string>? receivingIds, CancellationToken ct)
    {
        var today = DueStateCalculator.TodayVn(clock.UtcNow);
        var warnings = new List<string>();
        async Task<SheetResult> Sheet(SheetKind k) { var r = await sheets.ReadAsync(k, ct); if (r.Error is not null) warnings.Add(r.Error); return r; }
        var projectSheet = await Sheet(SheetKind.Projects); var lateSheet = await Sheet(SheetKind.Late);
        var issueSheet = await Sheet(SheetKind.Issues); var appSheet = await Sheet(SheetKind.Apps);
        var notes = ManualSheets.LateNotes(lateSheet.Rows);
        var y = year ?? today.Year;
        var requirements = await Payloads(SysDatasets.CustomerRequirement, ct);
        var ofYear = requirements.Where(r => Str(r.E, "CreateDate")?.StartsWith(y.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) == true).ToList();
        var departments = ofYear.Where(r => Str(r.E, "DepartmentReceive") is not null).GroupBy(r => Str(r.E, "DepartmentReceive")!)
            .Select(g => (Id: g.Key, Name: g.Select(r => Str(r.E, "DepartmentReceiveName")).FirstOrDefault(n => n is not null) ?? g.Key, N: g.Count()))
            .OrderByDescending(d => d.N).ToList();
        // default = the units that carry out deployment work; the user can tick others on the page
        var selected = receivingIds is { Count: > 0 } ? receivingIds.ToHashSet(StringComparer.OrdinalIgnoreCase)
            : departments.Where(d => d.Name.Equals(ReportDepartment, StringComparison.OrdinalIgnoreCase)).Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new OnePageReport("One-Page Report: P. TKDA CÔNG NGHIỆP & DÂN SINH", y, ISOWeek.GetWeekOfYear(today.ToDateTime(TimeOnly.MinValue)),
            today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            departments.Select(d => new ReportDepartment(d.Id, d.Name, d.N, selected.Contains(d.Id))).ToList(),
            [
                await Projects(projectSheet.Available ? ManualSheets.Projects(projectSheet.Rows) : null, notes, y, warnings, ct),
                await Solutions(y, today, notes, ct),
                Requirements(ofYear.Where(r => Str(r.E, "DepartmentReceive") is { } d && selected.Contains(d)).Select(r => r.E).ToList(), y),
                .. await FunnelSection(y, today, warnings, ct),
                .. ExtraSection(issueSheet, appSheet),
            ], warnings);
    }

    /// <summary>Funnel step names as the SYS dashboard shows them (OBSERVED, HAR 2026-12-24). Steps 5-7 are the ones that close a deal.</summary>
    public static readonly string[] FunnelSteps =
    [
        "Chưa đánh giá", "Nhận yêu cầu và đánh giá", "Giải pháp và báo giá sơ bộ", "Bảo vệ phương án", "Lên giải pháp chi tiết chuẩn bị hồ sơ thầu",
        "Tham dự thầu", "Đàm phán hợp đồng", "Ký hợp đồng, kickoff",
    ];
    public const int FirstClosingStep = 5;

    /// <summary>
    /// The department's value funnel (D-027): every requirement sits at one of SYS's steps 0-7, and the department's late solutions
    /// are placed on the step of the requirement they belong to (joined by the requirement's SYS id). A late solution on step 5-7 is flagged
    /// "NGUY HIỂM" because those steps decide whether the deal is closed. Only the current year is mirrored.
    /// </summary>
    private async Task<IEnumerable<ReportSection>> FunnelSection(int year, DateOnly today, List<string> warnings, CancellationToken ct)
    {
        var mirrored = await db.SysRecords.AsNoTracking().Where(r => r.Dataset == SysDatasets.FunnelYckh).Select(r => new { r.SysId, r.PayloadJson, r.LastSeenAt }).ToListAsync(ct);
        if (mirrored.Count == 0) { warnings.Add("Chưa có dữ liệu phễu giá trị YCKH từ SYS (chưa đồng bộ)."); return []; }
        if (year != today.Year) { warnings.Add($"Phễu giá trị YCKH chỉ có dữ liệu năm {today.Year}."); return []; }
        var latest = mirrored.Max(r => r.LastSeenAt);   // requirements SYS no longer returns keep an old LastSeenAt and are left out
        var reqs = mirrored.Where(r => r.LastSeenAt == latest).Select(r =>
        {
            using var doc = JsonDocument.Parse(r.PayloadJson); var e = doc.RootElement;
            return (Id: r.SysId, Code: Str(e, "Code") ?? "", Customer: Str(e, "CustomerName") ?? "", Step: Math.Clamp((int)Num(e, "StepIndex"), 0, FunnelSteps.Length - 1), Value: Num(e, "GiaTri"));
        }).ToList();
        var byId = reqs.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var solutions = await All((p, c) => queries.ListSolutionsAsync(null, null, p, SysDataQueries.MaxPageSize, "code", "asc", null, null, c), ct);
        var mine = solutions.Where(s => s.CustomerRequirementId is { } id && byId.ContainsKey(id)).ToList();
        var late = mine.Where(s => s.State == "Overdue").ToList();
        int StepOf(SolutionItem s) => byId[s.CustomerRequirementId!].Step;
        static double Bn(double v) => Math.Round(v / 1e9, 2);
        string Label(int i) => $"Bước {i}: {FunnelSteps[i]}";

        var perStep = Enumerable.Range(0, FunnelSteps.Length).Select(i => (Step: i, N: reqs.Count(r => r.Step == i), Value: reqs.Where(r => r.Step == i).Sum(r => r.Value),
            Solutions: mine.Count(s => StepOf(s) == i), Late: late.Where(s => StepOf(s) == i).ToList())).ToList();
        // each requirement sits on exactly one step, so a step is not a conversion of the previous one: the second figure is its share of the total
        ReportBarRow FunnelRow(int i, double v, double total) => new(Label(i), [v, total == 0 ? 0 : Math.Round(100.0 * v / total, 1)]);
        var countFunnel = perStep.Select((x, i) => FunnelRow(i, x.N, reqs.Count)).ToList();
        var valueFunnel = perStep.Select((x, i) => FunnelRow(i, Bn(x.Value), Bn(reqs.Sum(r => r.Value)))).ToList();
        var closingLate = late.Where(s => StepOf(s) >= FirstClosingStep).ToList();
        string Level(int step, int lateCount) => lateCount == 0 ? "Ổn" : step >= FirstClosingStep ? "NGUY HIỂM" : "Chú ý";

        return [new ReportSection($"PHỄU GIÁ TRỊ YCKH {today.Year}",
            [
                new("Tổng số YCKH (phễu)", reqs.Count.ToString(Vi)),
                new("Tổng giá trị (tỷ VNĐ)", Bn(reqs.Sum(r => r.Value)).ToString("N2", Vi)),
                new("YCKH ở bước chốt (5–7)", perStep.Where(x => x.Step >= FirstClosingStep).Sum(x => x.N).ToString(Vi), "amber"),
                new("GP trễ (thuộc YCKH trong phễu)", late.Count.ToString(Vi), late.Count > 0 ? "red" : "green"),
                new("GP trễ ở bước chốt (5–7)", closingLate.Count.ToString(Vi), closingLate.Count > 0 ? "red" : "green"),
                new("Giá trị YCKH có GP trễ ở bước chốt (tỷ VNĐ)", Bn(closingLate.Select(StepOfReq).Distinct().Sum(id => byId[id].Value)).ToString("N2", Vi), closingLate.Count > 0 ? "red" : "green"),
            ],
            [
                new("Phễu số lượng YCKH", ["Số lượng", "% trên tổng"], countFunnel, "funnel"),
                new("Phễu giá trị YCKH (tỷ VNĐ)", ["Giá trị (tỷ VNĐ)", "% trên tổng"], valueFunnel, "funnel"),
                new("Giải pháp theo bước phễu", ["Hoàn thành", "Đang triển khai", "Trễ", "Tạm dừng/hủy"],
                    perStep.Select(x => new ReportBarRow($"Bước {x.Step}", [mine.Count(s => StepOf(s) == x.Step && s.State == ProvisionalStatusRules.Completed),
                        mine.Count(s => StepOf(s) == x.Step && s.State is ProvisionalStatusRules.DueToday or ProvisionalStatusRules.NotDue or ProvisionalStatusRules.Unknown),
                        x.Late.Count, mine.Count(s => StepOf(s) == x.Step && s.State == ProvisionalStatusRules.Excluded)])).ToList(), "stacked"),
            ],
            [
                new("TỔNG HỢP THEO BƯỚC PHỄU", ["BƯỚC", "SỐ YCKH", "GIÁ TRỊ (TỶ VNĐ)", "SỐ GP", "GP TRỄ", "SỐ NGÀY TRỄ MAX", "MỨC ĐỘ"],
                    perStep.Select(x => (IReadOnlyList<string>)[Label(x.Step), x.N.ToString(Vi), Bn(x.Value).ToString("N2", Vi), x.Solutions.ToString(Vi), x.Late.Count.ToString(Vi),
                        (x.Late.Count == 0 ? 0 : x.Late.Max(s => s.DaysOverdue)).ToString(Vi), Level(x.Step, x.Late.Count)]).ToList()),
                new("GIẢI PHÁP TRỄ THEO BƯỚC PHỄU (bước 5–7 là bước chốt dự án)", ["STT", "BƯỚC", "MÃ GP", "TÊN GP", "MÃ YCKH", "KHÁCH HÀNG", "PIC", "SỐ NGÀY TRỄ", "GIÁ TRỊ YCKH (TỶ VNĐ)", "MỨC ĐỘ"],
                    late.OrderByDescending(StepOf).ThenByDescending(s => s.DaysOverdue)
                        .Select((s, i) => { var r = byId[s.CustomerRequirementId!]; return (IReadOnlyList<string>)[(i + 1).ToString(Vi), Label(r.Step), s.Code ?? "", s.Name ?? "", r.Code, r.Customer, s.ReceiverName ?? "", s.DaysOverdue.ToString(Vi), Bn(r.Value).ToString("N2", Vi), Level(r.Step, 1)]; }).ToList()),
            ])];

        string StepOfReq(SolutionItem s) => s.CustomerRequirementId!;
    }

    private static IEnumerable<ReportSection> ExtraSection(SheetResult issues, SheetResult apps)
    {
        var tables = new List<ReportTable>();
        if (issues.Available) tables.Add(new("VẤN ĐỀ CÁC DỰ ÁN", ["STT", "MÃ DA", "TÊN DA", "GIAI ĐOẠN", "VẤN ĐỀ KHÓ KHĂN", "PHƯƠNG ÁN ĐỀ XUẤT", "KẾ HOẠCH", "TÌNH TRẠNG"], ManualSheets.Issues(issues.Rows)));
        if (apps.Available) tables.Add(new("ỨNG DỤNG", ["MẢNG KINH DOANH", "ỨNG DỤNG", "SẢN PHẨM", "DỰ ÁN ĐANG FOLLOW", "DỰ ÁN ĐANG TRIỂN KHAI", "GP ĐANG FOLLOW", "GP ĐANG TRIỂN KHAI", "TÀI LIỆU"], ManualSheets.Apps(apps.Rows)));
        if (tables.Count > 0) yield return new ReportSection("VẤN ĐỀ VÀ ỨNG DỤNG", [], [], tables);
    }

    /// <summary>Revenue and project stage come from the department's sheet (SYS has no recognised revenue or stage).</summary>
    private static (ReportKpi Kpi, List<ReportBars> Charts) FromSheet(IReadOnlyList<ManualProject>? manual)
    {
        if (manual is null) return (new("Doanh thu ghi nhận", "Chưa có nguồn", "gray"), []);
        var revenue = manual.Sum(p => p.Revenue);
        var byUnit = manual.Where(p => p.Revenue > 0).GroupBy(p => SalesUnits.GetValueOrDefault(p.Dept) ?? (p.Dept.Length > 0 ? p.Dept : NoSales))
            .Select(g => new ReportBarRow(g.Key, [Math.Round(g.Sum(p => p.Revenue) / 1e9, 1)])).OrderByDescending(r => r.Values[0]).ToList();
        bool Late(ManualProject p) => p.Progress.Contains("Chậm", StringComparison.OrdinalIgnoreCase);
        var stages = ManualSheets.Stages.Select(s =>
        {
            var inStage = manual.Where(p => string.Equals(p.Stage, s, StringComparison.OrdinalIgnoreCase)).ToList();
            return new ReportBarRow(s, [inStage.Count, inStage.Count(Late), inStage.Where(Late).Select(p => p.DaysLate).DefaultIfEmpty(0).Max()]);
        }).ToList();
        return (new("Doanh thu ghi nhận", revenue > 0 ? Money(revenue) : "Chưa có", "blue"),
        [
            new("Doanh thu theo phòng kinh doanh (tỷ VNĐ)", ["Doanh thu"], byUnit),
            new("Tiến độ dự án theo giai đoạn", ["Đang triển khai", "Chậm", "Số ngày chậm (max)"], stages, "stages"),
        ]);
    }

    private async Task<ReportSection> Projects(IReadOnlyList<ManualProject>? manual, IReadOnlyDictionary<string, LateNote> notes, int year, List<string> warnings, CancellationToken ct)
    {
        var projects = await All((p, c) => queries.ListProjectsAsync(null, p, SysDataQueries.MaxPageSize, "code", "asc", null, null, c), ct);
        var late = await All((p, c) => queries.ListPlanItemsAsync(null, ProvisionalStatusRules.Overdue, null, null, p, SysDataQueries.MaxPageSize, null, null, c), ct);
        var maxLate = late.GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.Max(r => r.Item.DaysOverdue));
        var payloads = (await Payloads(SysDatasets.Project, ct)).ToDictionary(r => r.Id, r => r.E);
        var sales = payloads.Values.Select(e => (Dept: Str(e, "PhongKinhDoanName") ?? NoSales, Value: Num(e, "SaleNoVAT"), Revenue: Num(e, "DoanhThuGhiNhan"))).ToList();
        var sheet = FromSheet(manual);
        var revenue = await RevenueFromSys(payloads, year, warnings, ct);
        var overdue = projects.Where(p => p.Plan.State == "HasOverdue").OrderByDescending(p => maxLate.GetValueOrDefault(p.Id)).ToList();
        return new ReportSection("DỰ ÁN",
            [
                new("Tổng số DA", projects.Count.ToString(Vi)),
                new("Giá trị bán (chưa VAT)", Money(sales.Sum(s => s.Value)), "green"),
                .. (revenue ?? [sheet.Kpi]),
                new("Hoàn thành kế hoạch", projects.Count(p => p.Plan.State == ProvisionalStatusRules.Completed).ToString(Vi), "green"),
                new("Đang thực hiện", projects.Count(p => p.Plan.State == "InProgress").ToString(Vi), "amber"),
                new("DA có việc trễ", overdue.Count.ToString(Vi), "red"),
                new("Số ngày trễ max", (maxLate.Count == 0 ? 0 : maxLate.Values.Max()).ToString(Vi), "red"),
            ],
            [Donut("Tình trạng dự án theo kế hoạch",
                ("Hoàn thành kế hoạch", projects.Count(p => p.Plan.State == ProvisionalStatusRules.Completed)),
                ("Đang thực hiện", projects.Count(p => p.Plan.State == "InProgress")),
                ("Có việc trễ", overdue.Count),
                ("Khác / chưa có kế hoạch", projects.Count(p => p.Plan.State is not (ProvisionalStatusRules.Completed or "InProgress" or "HasOverdue")))),
             new("Giá trị bán theo phòng kinh doanh (tỷ VNĐ)", ["Giá trị bán"],
                sales.GroupBy(s => s.Dept).Select(g => new ReportBarRow(g.Key, [Math.Round(g.Sum(s => s.Value) / 1e9, 1)])).Where(r => r.Values[0] > 0).OrderByDescending(r => r.Values[0]).ToList()), .. sheet.Charts],
            [new("DỰ ÁN CHẬM TIẾN ĐỘ", ["STT", "MÃ DA", "TÊN DA", "PIC", "SỐ NGÀY TRỄ", "NGUYÊN NHÂN", "HÀNH ĐỘNG"],
                overdue.Select((p, i) => (IReadOnlyList<string>)[(i + 1).ToString(Vi), p.Code ?? "", p.Name ?? "", p.QldaName ?? "", maxLate.GetValueOrDefault(p.Id).ToString(Vi), Note(notes, p.Code).Cause, Note(notes, p.Code).Action]).ToList())]);
    }

    /// <summary>
    /// Revenue from SYS payment milestones (D-028), for the department's projects whose start date (DateFrom) is in the year, in two readings:
    /// 1) actual collection: every amount collected so far is added; 2) by acceptance: a project's collected money counts only once its
    /// "nghiệm thu / quyết toán" milestone is fully collected (PROVISIONAL reading of "nghiệm thu xong mới tính"). Null = no payment data yet (the sheet is used).
    /// </summary>
    private async Task<ReportKpi[]?> RevenueFromSys(Dictionary<string, JsonElement> projects, int year, List<string> warnings, CancellationToken ct)
    {
        var pay = (await Payloads(SysDatasets.ProjectPayment, ct)).ToDictionary(r => r.Id, r => r.E);
        if (pay.Count == 0) { warnings.Add("Chưa có dữ liệu tiến độ thu tiền từ SYS (chưa đồng bộ); doanh thu lấy từ Google Sheet."); return null; }
        var prefix = year.ToString(CultureInfo.InvariantCulture);
        var ofYear = projects.Where(p => Str(p.Value, "DateFrom")?.StartsWith(prefix, StringComparison.Ordinal) == true).ToList();
        var missing = ofYear.Count(p => !pay.ContainsKey(p.Key));
        if (missing > 0) warnings.Add($"{missing} dự án bắt đầu năm {year} chưa đọc được tiến độ thu tiền từ SYS.");
        double actual = 0, accepted = 0; int acceptedProjects = 0;
        foreach (var (id, _) in ofYear)
        {
            if (!pay.TryGetValue(id, out var e) || !e.TryGetProperty("Models", out var models) || models.ValueKind != JsonValueKind.Array) continue;
            var ms = models.EnumerateArray().ToList();
            var total = ms.Sum(m => Num(m, "Collected"));
            actual += total;
            if (ms.Any(m => (Str(m, "Name") ?? "").Contains("nghiệm thu", StringComparison.OrdinalIgnoreCase) && Num(m, "PlanAmount") > 0 && Num(m, "Collected") >= Num(m, "PlanAmount") - 1))
            { accepted += total; acceptedProjects++; }
        }
        return [new("Doanh thu ghi nhận (thực thu)", Money(actual), "blue"), new($"Doanh thu ghi nhận theo nghiệm thu ({acceptedProjects} DA)", Money(accepted), "blue")];
    }

    private static LateNote Note(IReadOnlyDictionary<string, LateNote> notes, string? code) =>
        code is not null && notes.TryGetValue(code, out var n) ? n : new LateNote("", "");

    private async Task<ReportSection> Solutions(int year, DateOnly today, IReadOnlyDictionary<string, LateNote> notes, CancellationToken ct)
    {
        var marker = $"GP.{year}.";
        var all = (await All((p, c) => queries.ListSolutionsAsync(marker, null, p, SysDataQueries.MaxPageSize, "code", "asc", null, null, c), ct))
            .Where(s => s.Code?.Contains(marker, StringComparison.Ordinal) == true).ToList();
        var sales = (await Payloads(SysDatasets.Solution, ct)).ToDictionary(r => r.Id, r => Str(r.E, "TenPhongKinhDoanh") ?? NoSales);
        DateOnly? Due(SolutionItem s) => ProvisionalStatusRules.Date(s.PlanDueDate);
        // done = SYS recorded an actual date; open ones with status 6/7 are never counted late (unverified meaning)
        int Group(SolutionItem s) => !string.IsNullOrWhiteSpace(s.ActualDueDate) ? 0 : s.StatusRaw is "6" or "7" ? 3 : Due(s) < today ? 2 : 1;
        var late = all.Where(s => Group(s) == 2).OrderByDescending(s => today.DayNumber - Due(s)!.Value.DayNumber).ToList();
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        string Count(int g) => all.Count(s => Group(s) == g).ToString(Vi);
        return new ReportSection($"GIẢI PHÁP {year}",
            [
                new("Tổng số GP", all.Count.ToString(Vi)),
                new("Hoàn thành", Count(0), "green"),
                new("Đang triển khai", Count(1), "amber"),
                new("Trễ", Count(2), "red"),
                new("Số ngày trễ max", (late.Count == 0 ? 0 : today.DayNumber - Due(late[0])!.Value.DayNumber).ToString(Vi), "red"),
                new("Sắp đến hạn (≤ 2 ngày)", all.Count(s => Group(s) == 1 && Due(s) is { } d && d.DayNumber - today.DayNumber is >= 0 and <= 2).ToString(Vi), "amber"),
                new("GP bắt đầu trong tuần", all.Count(s => ProvisionalStatusRules.Date(s.PlanStartDate) is { } d && d >= weekStart && d <= weekStart.AddDays(6)).ToString(Vi)),
                new("Tạm dừng / hủy (chưa xong)", Count(3), "gray"),
                new("Tỉ lệ hoàn thành", Percent(all.Count(s => Group(s) == 0), all.Count), "green"),
            ],
            [Donut("Tỉ lệ giải pháp theo tình trạng",
                ("Hoàn thành", all.Count(s => Group(s) == 0)), ("Đang triển khai", all.Count(s => Group(s) == 1)),
                ("Trễ", all.Count(s => Group(s) == 2)), ("Tạm dừng/hủy", all.Count(s => Group(s) == 3))),
             new("Số lượng GP theo phòng kinh doanh", ["Hoàn thành", "Đang triển khai", "Trễ", "Tạm dừng/hủy"],
                all.GroupBy(s => sales.GetValueOrDefault(s.Id) ?? NoSales)
                    .Select(g => new ReportBarRow(g.Key, Enumerable.Range(0, 4).Select(i => (double)g.Count(s => Group(s) == i)).ToList()))
                    .OrderByDescending(r => r.Values.Sum()).ToList(), "stacked")],
            [new("GIẢI PHÁP CHẬM TIẾN ĐỘ", ["STT", "MÃ GP", "TÊN GP", "PIC", "SỐ NGÀY TRỄ", "NGUYÊN NHÂN", "HÀNH ĐỘNG"],
                late.Select((s, i) => (IReadOnlyList<string>)[(i + 1).ToString(Vi), s.Code ?? "", s.Name ?? "", s.ReceiverName ?? "", (today.DayNumber - Due(s)!.Value.DayNumber).ToString(Vi), Note(notes, s.Code).Cause, Note(notes, s.Code).Action]).ToList())]);
    }

    private static ReportSection Requirements(IReadOnlyList<JsonElement> reqs, int year)
    {
        static bool HasSolution(JsonElement e) => e.TryGetProperty("ListSolution", out var l) && l.ValueKind == JsonValueKind.Array && l.GetArrayLength() > 0;
        static bool Chosen(JsonElement e) => HasSolution(e) && e.GetProperty("ListSolution").EnumerateArray().Any(s => s.TryGetProperty("IsChosen", out var c) && c.ValueKind == JsonValueKind.True);
        static bool Quoted(JsonElement e) => e.TryGetProperty("ListQuotation", out var l) && l.ValueKind == JsonValueKind.Array && l.GetArrayLength() > 0;
        // IsChotBG is a number in SYS; only 1 is counted (the meaning of other values is not confirmed)
        static bool QuoteClosed(JsonElement e) => Quoted(e) && e.GetProperty("ListQuotation").EnumerateArray().Any(q => Num(q, "IsChotBG") == 1);
        int total = reqs.Count, has = reqs.Count(HasSolution), chosen = reqs.Count(Chosen), quoted = reqs.Count(Quoted), closed = reqs.Count(QuoteClosed);
        (string Label, int N)[] steps = [("Tổng số YCKH", total), ("Đã có GP", has), ("Đã chốt GP", chosen), ("Đã có BG", quoted), ("Đã chốt BG", closed)];
        var funnel = steps.Select((s, i) => new ReportBarRow(s.Label, [s.N, i == 0 ? 100 : steps[i - 1].N == 0 ? 0 : Math.Round(100.0 * s.N / steps[i - 1].N)])).ToList();
        var bySales = reqs.GroupBy(e => Str(e, "DepartmentRequestName") ?? NoSales)
            .Select(g => (Dept: g.Key, Total: g.Count(), Has: g.Count(HasSolution), Chosen: g.Count(Chosen), Quoted: g.Count(Quoted), Closed: g.Count(QuoteClosed))).OrderByDescending(x => x.Total).ToList();
        return new ReportSection($"YÊU CẦU KHÁCH HÀNG {year}",
            [
                new("Tổng số YCKH", total.ToString(Vi)),
                new("Đã có GP", has.ToString(Vi), "green"),
                new("Đã chốt GP", chosen.ToString(Vi), "amber"),
                new("Đã có BG", quoted.ToString(Vi)),
                new("Đã chốt BG", closed.ToString(Vi), "green"),
                new("Chưa có GP", (total - has).ToString(Vi), "red"),
                new("Tỉ lệ có GP", Percent(has, total), "green"),
            ],
            [
                new("Phễu chuyển đổi YCKH", ["Số lượng", "% so với bước trước"], funnel, "funnel"),
                Donut("Tỉ lệ chuyển đổi YCKH → chốt BG", ("Đã chốt BG", closed), ("Chưa chốt BG", total - closed)),
                new("YCKH theo phòng kinh doanh", ["YCKH", "Đã có GP", "Đã chốt GP", "Đã có BG", "Đã chốt BG"], bySales.Select(x => new ReportBarRow(x.Dept, [x.Total, x.Has, x.Chosen, x.Quoted, x.Closed])).ToList()),
            ],
            [new("TỈ LỆ CHUYỂN ĐỔI THEO PHÒNG KINH DOANH", ["PHÒNG KINH DOANH", "YCKH", "ĐÃ CÓ GP", "ĐÃ CHỐT GP", "ĐÃ CÓ BG", "ĐÃ CHỐT BG", "TỈ LỆ CÓ GP"],
                bySales.Select(x => (IReadOnlyList<string>)[x.Dept, x.Total.ToString(Vi), x.Has.ToString(Vi), x.Chosen.ToString(Vi), x.Quoted.ToString(Vi), x.Closed.ToString(Vi), Percent(x.Has, x.Total)]).ToList())]);
    }

    /// <summary>A round chart: one row per slice; the page shows the first slice's share in the middle.</summary>
    private static ReportBars Donut(string title, params (string Label, int N)[] slices) =>
        new(title, ["Số lượng"], slices.Select(s => new ReportBarRow(s.Label, [s.N])).ToList(), "donut");

    private static string Percent(int part, int total) => total == 0 ? "—" : Math.Round(100.0 * part / total).ToString(Vi) + "%";
    private static string Money(double v) => Math.Round(v).ToString("N0", Vi) + " VNĐ";

    private static async Task<List<T>> All<T>(Func<int, CancellationToken, Task<PagedResult<T>>> read, CancellationToken ct)
    {
        var all = new List<T>();
        for (var page = 1; ; page++)
        {
            var r = await read(page, ct);
            all.AddRange(r.Items);
            if (r.Items.Count == 0 || all.Count >= r.Total) return all;
        }
    }

    private async Task<List<(string Id, JsonElement E)>> Payloads(string dataset, CancellationToken ct) =>
        (await db.SysRecords.AsNoTracking().Where(r => r.Dataset == dataset).Select(r => new { r.SysId, r.PayloadJson }).ToListAsync(ct))
        .Select(r => { using var doc = JsonDocument.Parse(r.PayloadJson); return (r.SysId, doc.RootElement.Clone()); }).ToList();

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
}
