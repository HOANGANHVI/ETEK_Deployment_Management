using ETEK.DeploymentManagement.Domain.Tasks;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

public sealed class SysDataQueries(AppDbContext db, IOptions<SysIntegrationOptions> options, IClock clock, ISysCredentialSource? credentials = null) : ISysDataQueries
{
    public const int MaxPageSize = 200;

    public async Task<SourceStatus> GetSourceStatusAsync(CancellationToken ct)
    {
        var o = options.Value;
        var counts = await db.SysRecords.AsNoTracking().GroupBy(r => r.Dataset).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        var datasets = new List<SyncDatasetStatus>();
        foreach (var ds in SysDatasets.All)
        {
            var last = await db.SyncRuns.AsNoTracking().Where(r => r.Dataset == ds).OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct);
            var lastOk = await db.SyncRuns.AsNoTracking().Where(r => r.Dataset == ds && (r.Status == SyncStatuses.Succeeded || r.Status == SyncStatuses.Partial))
                .OrderByDescending(r => r.StartedAt).Select(r => r.FinishedAt).FirstOrDefaultAsync(ct);
            datasets.Add(new SyncDatasetStatus(ds, counts.FirstOrDefault(c => c.Key == ds)?.N ?? 0, lastOk, last is null ? null : SysSyncService.ToResult(last)));
        }
        var account = credentials is null ? null : await credentials.GetAsync(ct);
        var missing = account is null ? o.MissingSettings() : o.MissingSettings(account.Username, account.Password);
        return new SourceStatus("SYS", o.Enabled, missing.Count == 0, missing, datasets);
    }

    public async Task<IReadOnlyList<SyncRunResult>> GetRecentRunsAsync(int limit, CancellationToken ct) =>
        (await db.SyncRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(Math.Clamp(limit, 1, 200)).ToListAsync(ct))
        .Select(SysSyncService.ToResult).ToList();

    // ---------------- projects ----------------
    public async Task<PagedResult<ProjectItem>> ListProjectsAsync(string? q, int page, int pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct)
    {
        var all = (await LoadProjects(ct)).Where(p => string.IsNullOrEmpty(status) || p.StatusRaw == status)
            .Where(p => string.IsNullOrEmpty(state) || p.Plan.State == state);
        return Page(Order(Filter(all, q, p => p.Code, p => p.Name, p => p.CustomerName), ProjectSorts, sort, dir, p => p.Id), page, pageSize);
    }

    public async Task<ProjectItem?> GetProjectAsync(string id, CancellationToken ct) =>
        (await LoadProjects(ct)).FirstOrDefault(p => p.Id == id);

    private async Task<List<ProjectItem>> LoadProjects(CancellationToken ct)
    {
        var plans = await LoadPlansByProject(ct);
        var groups = (await Load(SysDatasets.EmployeeGroup, ct)).ToDictionary(r => r.SysId, r => WithRoot(r, e => SysJson.Str(e, "Name")), StringComparer.Ordinal);
        return (await Load(SysDatasets.Project, ct)).Select(r =>
        {
            var p = ToProject(r);
            return p with
            {
                Plan = ProvisionalStatusRules.Project(plans.TryGetValue(r.SysId, out var l) ? l.Items : []),
                EmployeeGroupName = p.EmployeeGroupId is { Length: > 0 } g ? groups.GetValueOrDefault(g) : null,
            };
        }).ToList();
    }

    /// <summary>
    /// The solution -> project link carries ProjectCode but ProjectId is always empty in real data (verified 2026-12-02). Fill ProjectId from the
    /// project with that exact Code (a business code, not a display name); links whose code matches no synced project stay unresolved.
    /// </summary>
    private async Task<Dictionary<string, string>> ProjectIdByCode(CancellationToken ct)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var r in await Load(SysDatasets.Project, ct))
            if (WithRoot(r, e => SysJson.Str(e, "Code")) is { Length: > 0 } code) map.TryAdd(code, r.SysId);
        return map;
    }

    private static SolutionItem Resolve(SolutionItem s, Dictionary<string, string> byCode) => s with
    {
        Projects = s.Projects.Select(l => string.IsNullOrWhiteSpace(l.ProjectId) && l.ProjectCode is { Length: > 0 } c && byCode.TryGetValue(c, out var id) ? l with { ProjectId = id } : l).ToList(),
    };

    // ---------------- plans ----------------
    public async Task<ProjectPlanDto?> GetProjectPlanAsync(string projectId, CancellationToken ct)
    {
        var r = await db.SysRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Dataset == SysDatasets.ProjectPlan && x.SysId == projectId, ct);
        return r is null ? null : new ProjectPlanDto(projectId, r.LastSeenAt, ParsePlan(r));
    }

    public async Task<PagedResult<PlanItemRow>> ListPlanItemsAsync(string? q, string? state, string? projectId, string? assigneeId, int page, int pageSize, string? sort, string? dir, CancellationToken ct)
    {
        var projects = (await Load(SysDatasets.Project, ct)).ToDictionary(r => r.SysId, r => ToProject(r));
        var rows = (await LoadPlansByProject(ct)).SelectMany(kv => kv.Value.Items.Select(i =>
            new PlanItemRow(kv.Key, projects.GetValueOrDefault(kv.Key)?.Code, projects.GetValueOrDefault(kv.Key)?.Name, i)))
            .Where(r => string.IsNullOrEmpty(projectId) || r.ProjectId == projectId)
            .Where(r => string.IsNullOrEmpty(assigneeId) || (r.Item.AssigneeIds?.Contains(assigneeId) ?? false))
            .Where(r => string.IsNullOrEmpty(state) || r.Item.State == state);
        // default order: earliest planned due date first (so overdue work with the oldest deadline is on top); missing dates last
        return Page(Order(Filter(rows, q, r => r.Item.PlanName, r => r.ProjectCode, r => r.ProjectName, r => r.Item.ResponsiblePersonName, r => r.Item.StageName),
            PlanRowSorts, sort ?? "due", dir, r => r.ProjectId + "|" + (r.Item.Id ?? "")), page, pageSize);
    }

    private sealed record PlanSet(List<PlanItemDto> Items);

    private async Task<Dictionary<string, PlanSet>> LoadPlansByProject(CancellationToken ct) =>
        (await Load(SysDatasets.ProjectPlan, ct)).ToDictionary(r => r.SysId, r => new PlanSet(ParsePlan(r)));

    private List<PlanItemDto> ParsePlan(SysRecord r) => ParsePlanPayload(r.PayloadJson, clock.UtcNow);

    internal static List<PlanItemDto> ParsePlanPayload(string payloadJson, DateTimeOffset now)
    {
        using var doc = JsonDocument.Parse(payloadJson);
        // Many parent/stage rows have no PlanName; show the nearest named ancestor so every row can be read.
        string? Label(JsonElement e) => SysJson.Str(e, "PlanName") ?? SysJson.Str(e, "StageName") ?? SysJson.Str(e, "ContractName") ?? SysJson.Str(e, "PhaseName");
        var labelById = doc.RootElement.EnumerateArray().Where(e => SysJson.Str(e, "Id") != null).GroupBy(e => SysJson.Str(e, "Id")!).ToDictionary(g => g.Key, g => Label(g.First()));
        var flat = doc.RootElement.EnumerateArray().Select(e =>
        {
            var done = SysJson.Str(e, "DoneRatio"); var status = SysJson.Str(e, "Status"); var due = SysJson.Str(e, "PlanDueDate");
            var (state, days) = ProvisionalStatusRules.PlanItem(done, status, due, now);
            return new PlanItemDto(
                SysJson.Str(e, "Id"), SysJson.Str(e, "ParentId"), int.TryParse(SysJson.Str(e, "Level"), out var lv) ? lv : null,
                SysJson.Str(e, "PlanName"), SysJson.Str(e, "StageName"), SysJson.Str(e, "ContractName"), SysJson.Str(e, "PhaseName"),
                SysJson.Str(e, "ResponsiblePersionName"),   // sic: spelling as observed
                SysJson.Str(e, "MainUserId"), done, status, SysJson.Str(e, "InternalStatus"),
                SysJson.Str(e, "PlanStartDate"), due, SysJson.Str(e, "ContractStartDate"), SysJson.Str(e, "ContractDueDate"),
                SysJson.Str(e, "EstimateTime"), state, days,
                SysJson.Str(e, "ParentId") is { } pid && labelById.TryGetValue(pid, out var pn) ? pn : null,
                Assignees(e));
        }).ToList();
        return BuildTree(flat);
    }

    /// <summary>
    /// Orders plan items depth-first by ParentId and numbers them (1, 1.1, 1.1.1 ...) in the order SYS returned the siblings.
    /// SYS 'Level' is 0 for every row in real data, so the hierarchy comes from ParentId only. Items whose parent is missing become roots;
    /// cycles cannot loop (each item is placed once).
    /// </summary>
    internal static List<PlanItemDto> BuildTree(List<PlanItemDto> items)
    {
        var ids = new HashSet<string>(items.Where(i => i.Id != null).Select(i => i.Id!), StringComparer.Ordinal);
        bool IsRoot(PlanItemDto i) => i.ParentId == null || !ids.Contains(i.ParentId) || i.ParentId == i.Id;
        var children = items.Where(i => !IsRoot(i)).GroupBy(i => i.ParentId!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var result = new List<PlanItemDto>(items.Count);
        var seen = new HashSet<PlanItemDto>(ReferenceEqualityComparer.Instance);
        void Walk(PlanItemDto it, string outline, int depth)
        {
            if (!seen.Add(it)) return;
            var kids = it.Id != null && children.TryGetValue(it.Id, out var k) ? k : [];
            result.Add(it with { Outline = outline, Depth = depth, ChildCount = kids.Count });
            var n = 1;
            foreach (var c in kids) Walk(c, outline + "." + n++, depth + 1);
        }
        var r = 1;
        foreach (var root in items.Where(IsRoot)) Walk(root, (r++).ToString(), 0);
        foreach (var it in items) if (!seen.Contains(it)) Walk(it, (r++).ToString(), 0);   // unreachable (cyclic) leftovers
        return result;
    }

    // ---------------- solutions / requirements ----------------
    public async Task<PagedResult<SolutionItem>> ListSolutionsAsync(string? q, string? projectId, int page, int pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct)
    {
        var byCode = await ProjectIdByCode(ct);
        var all = (await Load(SysDatasets.Solution, ct)).Select(r => Resolve(ToSolution(r), byCode))
            .Where(s => string.IsNullOrEmpty(projectId) || s.Projects.Any(p => p.ProjectId == projectId))
            .Where(s => string.IsNullOrEmpty(status) || s.StatusRaw == status)
            .Where(s => string.IsNullOrEmpty(state) || s.State == state);
        return Page(Order(Filter(all, q, s => s.Code, s => s.Name, s => s.CustomerName), SolutionSorts, sort, dir, s => s.Id), page, pageSize);
    }

    public async Task<PagedResult<RequirementItem>> ListRequirementsAsync(string? q, int page, int pageSize, string? sort, string? dir, string? status, CancellationToken ct)
    {
        var all = (await Load(SysDatasets.CustomerRequirement, ct)).Select(ToRequirement).Where(r => string.IsNullOrEmpty(status) || r.StatusRaw == status);
        return Page(Order(Filter(all, q, r => r.Code, r => r.Name, r => r.CustomerName), RequirementSorts, sort, dir, r => r.Id), page, pageSize);
    }

    public async Task<SolutionItem?> GetSolutionAsync(string id, CancellationToken ct)
    {
        await LoadDoneRequirements(ct);
        return await db.SysRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Dataset == SysDatasets.Solution && x.SysId == id, ct) is { } r ? Resolve(ToSolution(r), await ProjectIdByCode(ct)) with { Extra = ToSolutionExtra(r) } : null;
    }

    public async Task<RequirementDetail?> GetRequirementAsync(string id, CancellationToken ct)
    {
        var r = await db.SysRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Dataset == SysDatasets.CustomerRequirement && x.SysId == id, ct);
        if (r is null) return null;
        // join by the stable SYS id only (never by code/name)
        var byCode = await ProjectIdByCode(ct);
        var sols = (await Load(SysDatasets.Solution, ct)).Select(x => Resolve(ToSolution(x), byCode)).Where(s => s.CustomerRequirementId == id).OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase).ToList();
        return new RequirementDetail(ToRequirement(r), sols);
    }

    /// <summary>Assignee ids = SYS USER ACCOUNT ids: ListIdUserId (array of GUIDs) plus MainUserId (always inside the list in real data). NOT employee ids.</summary>
    private static IReadOnlyList<string> Assignees(JsonElement e)
    {
        var ids = new List<string>();
        if (SysJson.Prop(e, "ListIdUserId") is { ValueKind: JsonValueKind.Array } arr)
            foreach (var x in arr.EnumerateArray()) if (x.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.GetString())) ids.Add(x.GetString()!.Trim());
        if (SysJson.Str(e, "MainUserId")?.Trim() is { Length: > 0 } main && !ids.Contains(main)) ids.Add(main);
        return ids.Distinct(StringComparer.Ordinal).ToList();
    }

    // ---------------- plan assignees: SYS user accounts (a different id space from employees) ----------------
    private sealed class AAcc(string id)
    {
        public string Id { get; } = id;
        public List<string> Names { get; } = [];
        public int PlanItems, PlanDone, PlanOverdue, PlanOpen, PlanExcluded;
    }

    public async Task<PagedResult<AssigneeItem>> ListAssigneesAsync(string? q, int page, int pageSize, string? dir, CancellationToken ct)
    {
        var acc = new Dictionary<string, AAcc>(StringComparer.Ordinal);
        foreach (var plan in (await LoadPlansByProject(ct)).Values)
            foreach (var i in plan.Items)
                foreach (var id in i.AssigneeIds ?? [])
                {
                    if (!acc.TryGetValue(id, out var a)) acc[id] = a = new AAcc(id);
                    a.PlanItems++;
                    switch (i.State)
                    {
                        case ProvisionalStatusRules.Completed: a.PlanDone++; break;
                        case ProvisionalStatusRules.Overdue: a.PlanOverdue++; break;
                        case ProvisionalStatusRules.Excluded: a.PlanExcluded++; break;
                        default: a.PlanOpen++; break;
                    }
                    // a comma-joined multi-assignee name is never attributed to one account
                    if (id == i.MainUserId && i.ResponsiblePersonName is { } n && !n.Contains(',') && !string.IsNullOrWhiteSpace(n)) a.Names.Add(n.Trim());
                }
        var all = acc.Values.Select(a =>
        {
            var best = a.Names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            return new AssigneeItem(a.Id, best, a.Names.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), new AssigneeLoad(a.PlanItems, a.PlanDone, a.PlanOverdue, a.PlanOpen, a.PlanExcluded));
        });
        if (!string.IsNullOrWhiteSpace(q))
        {
            var needle = q.Trim();
            all = all.Where(e => e.Id.Contains(needle, StringComparison.OrdinalIgnoreCase) || e.NameVariants.Any(n => n.Contains(needle, StringComparison.OrdinalIgnoreCase)));
        }
        // ordered by account name only (never by workload or overdue counts)
        var list = all.ToList();
        var named = list.Where(e => e.Name != null);
        var unnamed = list.Where(e => e.Name == null).OrderBy(e => e.Id, StringComparer.Ordinal);
        var ordered = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase) ? named.OrderByDescending(e => e.Name, StringComparer.OrdinalIgnoreCase) : named.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
        return Page(ordered.Concat(unnamed), page, pageSize);
    }

    // ---------------- employees (department list + people appearing by real employee id) ----------------
    private sealed class Acc(string id)
    {
        public string Id { get; } = id;
        public List<string> Names { get; } = [];
        public HashSet<string> Sources { get; } = [];
        public Dictionary<string, EmployeeLink> Projects { get; } = [];
        public Dictionary<string, EmployeeLink> Solutions { get; } = [];
        public Dictionary<string, EmployeeLink> Requirements { get; } = [];
        public Dictionary<string, EmployeeGroupRef> Groups { get; } = [];
        public bool InRoster;
        public string? Code;
        public string? RosterName;
        public int SolutionsOverdue;
    }

    private async Task<Dictionary<string, Acc>> BuildPeople(CancellationToken ct)
    {
        var acc = new Dictionary<string, Acc>(StringComparer.Ordinal);
        Acc A(string id) { if (!acc.TryGetValue(id, out var a)) acc[id] = a = new Acc(id); return a; }
        static void Name(Acc a, string? n) { if (!string.IsNullOrWhiteSpace(n)) a.Names.Add(n.Trim()); }

        // department employee list first, so every listed person exists even with no linked work
        foreach (var r in await Load(SysDatasets.Employee, ct))
        {
            var e = WithRoot(r, x => (Name: SysJson.Str(x, "EmployeeName"), Code: SysJson.Str(x, "EmployeeCode")));
            var a = A(r.SysId); a.InRoster = true; a.Code = e.Code; a.RosterName = e.Name; a.Sources.Add("employee.roster"); Name(a, e.Name);
        }
        var projects = (await LoadProjects(ct)).ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var p in projects.Values)
            if (!string.IsNullOrWhiteSpace(p.ManageId)) { var a = A(p.ManageId!); Name(a, p.QldaName); a.Sources.Add("project.ManageId"); AddProject(a, new EmployeeLink(p.Id, p.Code, p.Name, p.Plan.State), ManagerRole); }
        var groups = await LoadGroups(ct);
        // Group membership is shown on the person (the "Nhóm" row) but is NOT project participation (D-018): the department counts the people
        // SYS lists on the project (ProjectEmployee). Members of a group are attached only to people already known (department list).
        foreach (var g in groups.Values)
            foreach (var m in g.Members)
                if (acc.TryGetValue(m.Id, out var known) && known.InRoster) { known.Sources.Add("group.member"); known.Groups[g.Id] = new EmployeeGroupRef(g.Id, g.Code, g.Name); }
        foreach (var (pid, list) in await LoadProjectEmployees(ct))
            if (projects.TryGetValue(pid, out var pj))
                foreach (var m in list)
                {
                    var a = A(m.Id); Name(a, m.Name); a.Sources.Add("project.member");
                    if (!a.InRoster && string.IsNullOrEmpty(a.Code)) a.Code = m.Code;
                    AddProject(a, new EmployeeLink(pj.Id, pj.Code, pj.Name, pj.Plan.State), MemberRole(m.RoleName));
                }
        var byCode = await ProjectIdByCode(ct);
        foreach (var s in (await Load(SysDatasets.Solution, ct)).Select(r => Resolve(ToSolution(r), byCode)))
            if (!string.IsNullOrWhiteSpace(s.ReceiverId))
            {
                var a = A(s.ReceiverId!); Name(a, s.ReceiverName); a.Sources.Add("solution.ReceiverId"); a.Solutions[s.Id] = new EmployeeLink(s.Id, s.Code, s.Name, s.State);
                foreach (var l in s.Projects)
                    if (l.ProjectId is { Length: > 0 } pid && projects.TryGetValue(pid, out var proj)) AddProject(a, new EmployeeLink(proj.Id, proj.Code, proj.Name, proj.Plan.State), SolutionRole);
                if (s.State == ProvisionalStatusRules.Overdue) a.SolutionsOverdue++;
            }
        foreach (var r in (await Load(SysDatasets.CustomerRequirement, ct)).Select(ToRequirement))
            if (!string.IsNullOrWhiteSpace(r.ReceiverId)) { var a = A(r.ReceiverId!); Name(a, r.ReceiverName); a.Sources.Add("requirement.Reciever"); a.Requirements[r.Id] = new EmployeeLink(r.Id, r.Code, r.Name, null); }
        return acc;
    }

    private const string ManagerRole = "Quản lý dự án", SolutionRole = "Nhận giải pháp", ProjectMemberRole = "Thành viên dự án";

    private static string MemberRole(string? roleName) => string.IsNullOrWhiteSpace(roleName) ? ProjectMemberRole : ProjectMemberRole + " (" + roleName.Trim() + ")";

    private sealed record ProjectPerson(string Id, string? Name, string? Code, string? RoleName, DateTime? From, DateTime? To);

    private static DateTime? Date(string? v) => DateTime.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;

    /// <summary>project id -> people SYS lists on that project (dataset project_employee).</summary>
    private async Task<Dictionary<string, List<ProjectPerson>>> LoadProjectEmployees(CancellationToken ct) =>
        (await Load(SysDatasets.ProjectEmployee, ct)).ToDictionary(r => r.SysId, r => WithRoot(r, e =>
        {
            var list = new List<ProjectPerson>();
            if (SysJson.Prop(e, "Members") is { ValueKind: JsonValueKind.Array } arr)
                foreach (var m in arr.EnumerateArray())
                    if (SysJson.Str(m, "EmployeeId") is { Length: > 0 } mid)
                        list.Add(new ProjectPerson(mid, SysJson.Str(m, "EmployeeName"), SysJson.Str(m, "EmployeeCode"), SysJson.Str(m, "RoleName"), Date(SysJson.Str(m, "StartTime")), Date(SysJson.Str(m, "EndTime"))));
            return list;
        }), StringComparer.Ordinal);

    private sealed record MemberRec(string Id, string? Name, string? Code);
    private sealed record GroupRec(string Id, string? Code, string? Name, List<MemberRec> Members);

    private async Task<Dictionary<string, GroupRec>> LoadGroups(CancellationToken ct) =>
        (await Load(SysDatasets.EmployeeGroup, ct)).ToDictionary(r => r.SysId, r => WithRoot(r, e =>
        {
            var members = new List<MemberRec>();
            if (SysJson.Prop(e, "Members") is { ValueKind: JsonValueKind.Array } arr)
                foreach (var m in arr.EnumerateArray())
                    if (SysJson.Str(m, "EmployeeId") is { Length: > 0 } mid) members.Add(new MemberRec(mid, SysJson.Str(m, "EmployeeName"), SysJson.Str(m, "EmployeeCode")));
            return new GroupRec(r.SysId, SysJson.Str(e, "Code"), SysJson.Str(e, "Name"), members);
        }), StringComparer.Ordinal);

    public async Task<ProjectMembers?> GetProjectMembersAsync(string projectId, CancellationToken ct)
    {
        var p = (await LoadProjects(ct)).FirstOrDefault(x => x.Id == projectId);
        if (p is null) return null;
        var roster = (await Load(SysDatasets.Employee, ct)).ToDictionary(r => r.SysId, r => WithRoot(r, e => SysJson.Str(e, "EmployeeCode")), StringComparer.Ordinal);
        var groups = await LoadGroups(ct);
        var rows = new Dictionary<string, ProjectMember>(StringComparer.Ordinal);
        void Add(string id, string? name, string? code, string role, DateTime? from = null, DateTime? to = null)
        {
            if (rows.TryGetValue(id, out var ex)) { rows[id] = ex with { Role = ex.Role.Contains(role) ? ex.Role : ex.Role + " · " + role, Name = ex.Name ?? name, Code = ex.Code ?? code, From = ex.From ?? from, To = ex.To ?? to }; return; }
            rows[id] = new ProjectMember(id, name, code ?? roster.GetValueOrDefault(id), roster.ContainsKey(id), role, from, to);
        }
        if (!string.IsNullOrWhiteSpace(p.ManageId)) Add(p.ManageId!, p.QldaName, null, ManagerRole);
        GroupRec? g = p.EmployeeGroupId is { Length: > 0 } gid ? groups.GetValueOrDefault(gid) : null;
        // participants = the people SYS lists on the project (ProjectEmployee) + the QLDA (ManageId); the group is context only (D-018)
        var listed = (await LoadProjectEmployees(ct)).GetValueOrDefault(projectId) ?? [];
        foreach (var m in listed) Add(m.Id, m.Name, m.Code, MemberRole(m.RoleName), m.From, m.To);
        var cmp = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), ignoreCase: true);
        // manager first, then by name (a list of people, never ordered by workload or lateness)
        var ordered = rows.Values.OrderByDescending(r => r.Role.Contains(ManagerRole)).ThenBy(r => r.Name ?? "\uffff", cmp).ToList();
        return new ProjectMembers(p.Id, p.EmployeeGroupId, g?.Code, g?.Name ?? p.EmployeeGroupName, ordered, listed.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count());
    }

    private static void AddProject(Acc a, EmployeeLink link, string role)
    {
        if (a.Projects.TryGetValue(link.Id, out var ex))
        {
            var roles = (ex.Role ?? "").Split(" · ", StringSplitOptions.RemoveEmptyEntries).ToList();
            if (!roles.Contains(role)) roles.Add(role);
            a.Projects[link.Id] = ex with { Role = string.Join(" · ", roles) };
        }
        else a.Projects[link.Id] = link with { Role = role };
    }

    private static EmployeeItem ToEmployee(Acc a)
    {
        var variants = a.Names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // most frequent spelling; ties -> the longer one (a full name rather than a username)
        var best = !string.IsNullOrWhiteSpace(a.RosterName) ? a.RosterName.Trim()   // the SYS employee list spelling wins
            : a.Names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key.Length).Select(g => g.Key).FirstOrDefault();
        return new EmployeeItem(a.Id, best, variants, a.Sources.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            new EmployeeLoad(a.Projects.Count, a.Solutions.Count, a.Requirements.Count, a.SolutionsOverdue, a.Projects.Values.Count(l => l.Role?.Contains(ManagerRole) == true)), a.Code, a.InRoster);
    }

    public async Task<PagedResult<EmployeeItem>> ListEmployeesAsync(string? q, int page, int pageSize, string? dir, bool? roster, CancellationToken ct)
    {
        var all = (await BuildPeople(ct)).Values.Select(ToEmployee).Where(e => roster is null || e.InRoster == roster);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var needle = q.Trim();
            all = all.Where(e => e.Id.Contains(needle, StringComparison.OrdinalIgnoreCase) || (e.Code?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false) || e.NameVariants.Any(n => n.Contains(needle, StringComparison.OrdinalIgnoreCase)));
        }
        // Deliberately ordered by name only (people are not ranked by counts of work or overdue items).
        var cmp = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), ignoreCase: true);
        var named = all.Where(e => e.Name != null).ToList();
        var unnamed = all.Where(e => e.Name == null).OrderBy(e => e.Id, StringComparer.Ordinal);
        var ordered = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase) ? named.OrderByDescending(e => e.Name, cmp) : named.OrderBy(e => e.Name, cmp);
        return Page(ordered.Concat(unnamed), page, pageSize);
    }

    public async Task<EmployeeDetail?> GetEmployeeAsync(string id, CancellationToken ct)
    {
        var people = await BuildPeople(ct);
        if (!people.TryGetValue(id, out var a)) return null;
        static IReadOnlyList<EmployeeLink> Cap(Dictionary<string, EmployeeLink> d) => d.Values.OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase).Take(MaxPageSize).ToList();
        return new EmployeeDetail(ToEmployee(a), Cap(a.Projects), Cap(a.Solutions), Cap(a.Requirements), a.Groups.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            await BuildTimeline(a, ct));
    }

    private async Task<EmployeeTimeline> BuildTimeline(Acc a, CancellationToken ct)
    {
        var entries = new List<TimelineEntry>();
        var without = 0;
        static string D(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        void Add(string kind, EmployeeLink l, DateTime? from, DateTime? to, string basis, string? state)
        {
            if (from is null || to is null || to < from) { without++; return; }
            entries.Add(new TimelineEntry(kind, l.Id, l.Code, l.Name, D(from.Value), D(to.Value), basis, state, l.Role));
        }
        if (a.Projects.Count > 0)
        {
            var projects = (await LoadProjects(ct)).ToDictionary(p => p.Id, StringComparer.Ordinal);
            var assigned = await LoadProjectEmployees(ct);
            foreach (var l in a.Projects.Values)
            {
                var p = projects.GetValueOrDefault(l.Id);
                // the person's own assignment period when SYS lists them on the project, otherwise the project's planned span
                var mine = assigned.GetValueOrDefault(l.Id)?.FirstOrDefault(m => m.Id == a.Id);
                if (mine is { From: not null, To: not null }) Add("project", l, mine.From, mine.To, "StartTime → EndTime (thời gian tham gia dự án)", l.State);
                else Add("project", l, Date(p?.DateFrom), Date(p?.DateTo), "DateFrom → DateTo (của dự án)", l.State);
            }
        }
        var reqs = a.Requirements.Count == 0 ? []
            : (await Load(SysDatasets.CustomerRequirement, ct)).Where(r => a.Requirements.ContainsKey(r.SysId)).Select(ToRequirement).ToDictionary(r => r.Id, StringComparer.Ordinal);
        var covered = new HashSet<string>(StringComparer.Ordinal);   // requirements already drawn as part of a solution bar
        if (a.Solutions.Count > 0)
        {
            var byCode = await ProjectIdByCode(ct);
            var sols = (await Load(SysDatasets.Solution, ct)).Where(r => a.Solutions.ContainsKey(r.SysId)).Select(r => Resolve(ToSolution(r), byCode)).ToDictionary(s => s.Id, StringComparer.Ordinal);
            foreach (var l in a.Solutions.Values)
            {
                var s = sols.GetValueOrDefault(l.Id);
                DateTime? from = Date(s?.PlanStartDate), to = Date(s?.PlanDueDate);
                // D-021: a solution answering a requirement the same person received is one piece of work: receipt → solution due
                if (s?.CustomerRequirementId is { } rid && reqs.TryGetValue(rid, out var r) && to is not null)
                {
                    var receipt = Date(r.ReceiptDate);
                    var start = receipt is null || from < receipt ? from : receipt;
                    if (start is not null && start <= to)
                    {
                        covered.Add(rid);
                        entries.Add(new TimelineEntry("solution", l.Id, l.Code, l.Name, D(start.Value), D(to.Value), "Ngày tiếp nhận yêu cầu → PlanDueDate của giải pháp", l.State, l.Role, r.Code));
                        continue;
                    }
                }
                Add("solution", l, from, to, "PlanStartDate → PlanDueDate", l.State);
            }
        }
        foreach (var l in a.Requirements.Values.Where(l => !covered.Contains(l.Id)))
        {
            var r = reqs.GetValueOrDefault(l.Id);
            Add("requirement", l, Date(r?.ReceiptDate), Date(r?.PlanFinishDate), "ReceiptDate → PlanFinishDate", r?.StatusRaw);
        }
        var today = DueStateCalculator.TodayVn(clock.UtcNow).ToDateTime(TimeOnly.MinValue);
        var spans = entries.Select(e => (From: DateTime.Parse(e.From, System.Globalization.CultureInfo.InvariantCulture), To: DateTime.Parse(e.To, System.Globalization.CultureInfo.InvariantCulture))).ToList();
        var active = spans.Count(s => s.From <= today && today <= s.To);
        int peak = 0; string? peakWeek = null;
        if (spans.Count > 0)
        {
            static DateTime Monday(DateTime d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
            for (var w = Monday(spans.Min(s => s.From)); w <= spans.Max(s => s.To); w = w.AddDays(7))
            {
                var end = w.AddDays(6);
                var n = spans.Count(s => s.From <= end && s.To >= w);
                if (n > peak) { peak = n; peakWeek = D(w); }
            }
        }
        var ordered = entries.OrderBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.Kind, StringComparer.Ordinal).ThenBy(e => e.Code, StringComparer.OrdinalIgnoreCase).ToList();
        return new EmployeeTimeline(D(today), ordered, without, active, peak, peakWeek);
    }

    // ---------------- summary ----------------
    public async Task<SysSummary> GetSummaryAsync(CancellationToken ct)
    {
        var projects = await LoadProjects(ct);
        var solutions = (await Load(SysDatasets.Solution, ct)).Select(ToSolution).ToList();
        var reqs = (await Load(SysDatasets.CustomerRequirement, ct)).Select(ToRequirement).ToList();
        var plans = (await LoadPlansByProject(ct)).Values.SelectMany(p => p.Items).ToList();
        return new SysSummary(
            projects.Count, solutions.Count, reqs.Count, plans.Count,
            Count(projects.Select(p => p.StatusRaw)), Count(projects.Select(p => p.StatusRealityRaw)), Count(projects.Select(p => p.PriorityRaw)),
            Count(projects.Select(p => Month(p.DateTo)), sortKeys: true),
            Count(solutions.Select(s => s.StatusRaw)), Count(solutions.Select(s => Month(s.PlanDueDate)), sortKeys: true),
            Count(reqs.Select(r => r.StatusRaw)), Count(reqs.Select(r => Month(r.NgayKHCanBG)), sortKeys: true),
            DoneBuckets(plans.Select(p => p.DoneRatioRaw)), Count(plans.Select(p => p.StatusRaw)),
            projects.Where(p => p.DateFrom != null && p.DateTo != null).OrderBy(p => p.DateFrom, StringComparer.Ordinal).ThenBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
                .Select(p => new TimelineItem(p.Id, p.Code, p.Name, p.DateFrom, p.DateTo, p.StatusRaw, p.Plan.State)).ToList(),
            Count(projects.Select(p => p.Plan.State)), Count(solutions.Select(s => s.State)), Count(plans.Select(p => p.State)),
            ProvisionalStatusRules.Version,
            Ranges(reqs.Select(r => r.SolutionCount), [("0", 0), ("1", 1), ("2", 2), ("3 trở lên", int.MaxValue)]),
            Count(solutions.Select(s => s.Projects.Count > 0 ? "Đã gắn dự án" : "Chưa gắn dự án")),
            await OverdueByProject(projects, ct));
    }

    private async Task<IReadOnlyList<SummaryBucket>> OverdueByProject(List<ProjectItem> projects, CancellationToken ct)
    {
        var byId = projects.ToDictionary(p => p.Id, p => p.Code ?? p.Id);
        return (await LoadPlansByProject(ct)).Select(kv => new SummaryBucket(byId.GetValueOrDefault(kv.Key) ?? kv.Key, kv.Value.Items.Count(i => i.State == ProvisionalStatusRules.Overdue)))
            .Where(b => b.Count > 0).OrderByDescending(b => b.Count).ThenBy(b => b.Key, StringComparer.Ordinal).Take(12).ToList();
    }

    /// <summary>Group counts into fixed ranges (upper bounds inclusive); empty ranges are kept so charts always show the same bars.</summary>
    private static IReadOnlyList<SummaryBucket> Ranges(IEnumerable<int> values, (string Label, int Max)[] ranges)
    {
        var counts = new int[ranges.Length];
        foreach (var v in values) for (var i = 0; i < ranges.Length; i++) if (v <= ranges[i].Max) { counts[i]++; break; }
        return ranges.Select((r, i) => new SummaryBucket(r.Label, counts[i])).ToList();
    }

    public async Task<PeopleSummary> GetPeopleSummaryAsync(CancellationToken ct)
    {
        var all = (await BuildPeople(ct)).Values.ToList();
        var roster = all.Where(a => a.InRoster).ToList();
        bool Linked(Acc a) => a.Projects.Count + a.Solutions.Count + a.Requirements.Count > 0;
        var sources = all.SelectMany(a => a.Sources).Where(s => s != "employee.roster").GroupBy(s => s)
            .Select(g => new SummaryBucket(g.Key, g.Count())).OrderBy(b => b.Key, StringComparer.Ordinal).ToList();
        return new PeopleSummary(roster.Count, all.Count - roster.Count, roster.Count(Linked), roster.Count(a => !Linked(a)), roster.Count(a => a.SolutionsOverdue > 0), sources,
            Ranges(roster.Select(a => a.Solutions.Count), [("0", 0), ("1–2", 2), ("3–5", 5), ("6 trở lên", int.MaxValue)]),
            Ranges(roster.Select(a => a.Requirements.Count), [("0", 0), ("1–2", 2), ("3–5", 5), ("6 trở lên", int.MaxValue)]));
    }

    public async Task<AssigneeSummary> GetAssigneeSummaryAsync(CancellationToken ct)
    {
        var all = new List<AssigneeItem>();
        for (var pg = 1; ; pg++)
        {
            var part = await ListAssigneesAsync(null, pg, MaxPageSize, null, ct);
            all.AddRange(part.Items);
            if (all.Count >= part.Total || part.Items.Count == 0) break;
        }
        var states = new[] { (ProvisionalStatusRules.Completed, all.Sum(a => a.Load.PlanDone)), (ProvisionalStatusRules.Overdue, all.Sum(a => a.Load.PlanOverdue)),
            ("Open", all.Sum(a => a.Load.PlanOpen)), (ProvisionalStatusRules.Excluded, all.Sum(a => a.Load.PlanExcluded)) };
        return new AssigneeSummary(all.Count, all.Sum(a => a.Load.PlanItems), all.Count(a => a.Load.PlanOverdue > 0),
            states.Select(s => new SummaryBucket(s.Item1, s.Item2)).ToList(),
            Ranges(all.Select(a => a.Load.PlanItems), [("1–5", 5), ("6–10", 10), ("11–25", 25), ("26 trở lên", int.MaxValue)]));
    }

    private static IReadOnlyList<SummaryBucket> Count(IEnumerable<string?> values, bool sortKeys = false)
    {
        var g = values.GroupBy(v => string.IsNullOrWhiteSpace(v) ? "(trống)" : v!).Select(x => new SummaryBucket(x.Key, x.Count()));
        return (sortKeys ? g.OrderBy(b => b.Key == "(trống)" ? "~" : b.Key, StringComparer.Ordinal) : g.OrderByDescending(b => b.Count).ThenBy(b => b.Key, StringComparer.Ordinal)).ToList();
    }

    private static string? Month(string? date) => date is { Length: >= 7 } && char.IsDigit(date[0]) && date[4] == '-' ? date[..7] : null;

    // DoneRatio is passed through raw elsewhere; here it is only grouped into fixed numeric ranges (no meaning assigned).
    private static IReadOnlyList<SummaryBucket> DoneBuckets(IEnumerable<string?> values)
    {
        var order = new[] { "0", "1–49", "50–99", "100", "(trống)" };
        string B(string? v) => ProvisionalStatusRules.Num(v) is not { } d ? "(trống)" : d <= 0 ? "0" : d < 50 ? "1–49" : d < 100 ? "50–99" : "100";
        var counts = values.Select(B).GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count());
        return order.Where(counts.ContainsKey).Select(k => new SummaryBucket(k, counts[k])).ToList();
    }

    // ---------------- sorting: whitelisted keys only; ISO dates sort chronologically; missing values always last ----------------
    private static readonly Dictionary<string, Func<ProjectItem, string?>> ProjectSorts = new(StringComparer.OrdinalIgnoreCase)
    { ["code"] = p => p.Code, ["name"] = p => p.Name, ["customer"] = p => p.CustomerName, ["manager"] = p => p.ManagerName,
      ["dateFrom"] = p => p.DateFrom, ["dateTo"] = p => p.DateTo, ["kickOff"] = p => p.KickOffDate, ["status"] = p => p.StatusRaw, ["statusReality"] = p => p.StatusRealityRaw,
      ["state"] = p => p.Plan.State, ["overdue"] = p => (1000 - p.Plan.Overdue).ToString("D4") };   // more overdue items first when ascending
    private static readonly Dictionary<string, Func<SolutionItem, string?>> SolutionSorts = new(StringComparer.OrdinalIgnoreCase)
    { ["code"] = s => s.Code, ["name"] = s => s.Name, ["customer"] = s => s.CustomerName, ["receiver"] = s => s.ReceiverName,
      ["planStart"] = s => s.PlanStartDate, ["planDue"] = s => s.PlanDueDate, ["actualDue"] = s => s.ActualDueDate, ["status"] = s => s.StatusRaw,
      ["state"] = s => s.State, ["daysOverdue"] = s => (100000 - s.DaysOverdue).ToString("D6") };
    private static readonly Dictionary<string, Func<RequirementItem, string?>> RequirementSorts = new(StringComparer.OrdinalIgnoreCase)
    { ["code"] = r => r.Code, ["name"] = r => r.Name, ["customer"] = r => r.CustomerName, ["receiver"] = r => r.ReceiverName,
      ["ngayKHCanBG"] = r => r.NgayKHCanBG, ["planFinish"] = r => r.PlanFinishDate, ["status"] = r => r.StatusRaw };
    private static readonly Dictionary<string, Func<PlanItemRow, string?>> PlanRowSorts = new(StringComparer.OrdinalIgnoreCase)
    { ["code"] = r => r.ProjectCode, ["project"] = r => r.ProjectCode, ["plan"] = r => r.Item.PlanName, ["responsible"] = r => r.Item.ResponsiblePersonName,
      ["start"] = r => r.Item.PlanStartDate, ["due"] = r => r.Item.PlanDueDate, ["state"] = r => r.Item.State,
      ["done"] = r => ProvisionalStatusRules.Num(r.Item.DoneRatioRaw) is { } d ? ((int)Math.Round(d)).ToString("D3") : null,
      ["daysOverdue"] = r => (100000 - r.Item.DaysOverdue).ToString("D6") };

    private static IEnumerable<T> Order<T>(IEnumerable<T> src, Dictionary<string, Func<T, string?>> keys, string? sort, string? dir, Func<T, string> id)
    {
        var key = sort is not null && keys.TryGetValue(sort, out var k) ? k : keys.First().Value;
        var desc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
        var cmp = StringComparer.OrdinalIgnoreCase;
        var list = src.ToList();
        var withValue = list.Where(x => !string.IsNullOrEmpty(key(x)));
        var nulls = list.Where(x => string.IsNullOrEmpty(key(x))).OrderBy(id, StringComparer.Ordinal);
        var ordered = desc ? withValue.OrderByDescending(key, cmp).ThenBy(id, StringComparer.Ordinal) : withValue.OrderBy(key, cmp).ThenBy(id, StringComparer.Ordinal);
        return ordered.Concat(nulls);
    }

    // ---------------- helpers ----------------
    private async Task<List<SysRecord>> Load(string dataset, CancellationToken ct)
    {
        if (dataset == SysDatasets.Solution) await LoadDoneRequirements(ct);
        return await db.SysRecords.AsNoTracking().Where(r => r.Dataset == dataset).ToListAsync(ct);
    }

    /// <summary>Ids of requirements SYS shows as "Đã hoàn thành" (Status 2); read before solutions are mapped (D-025).</summary>
    private HashSet<string> doneRequirements = [];
    private async Task LoadDoneRequirements(CancellationToken ct)
    {
        var reqs = await db.SysRecords.AsNoTracking().Where(r => r.Dataset == SysDatasets.CustomerRequirement).ToListAsync(ct);
        doneRequirements = reqs.Where(r => WithRoot(r, e => SysJson.Str(e, "Status")) == "2").Select(r => r.SysId).ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<T> Filter<T>(IEnumerable<T> src, string? q, params Func<T, string?>[] fields)
    {
        if (string.IsNullOrWhiteSpace(q)) return src;
        var needle = q.Trim();
        return src.Where(x => fields.Any(f => f(x)?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true));
    }

    private static PagedResult<T> Page<T>(IEnumerable<T> ordered, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(1, page);
        var list = ordered.ToList();
        return new PagedResult<T>(list.Skip((page - 1) * pageSize).Take(pageSize).ToList(), page, pageSize, list.Count);
    }

    private static T WithRoot<T>(SysRecord r, Func<JsonElement, T> map)
    {
        using var doc = JsonDocument.Parse(r.PayloadJson);
        return map(doc.RootElement);
    }

    private static readonly ProjectPlanSummary EmptyPlan = new(0, 0, 0, 0, 0, 0, "NoPlan");

    private static ProjectItem ToProject(SysRecord r) => WithRoot(r, e => new ProjectItem(
        r.SysId, SysJson.Str(e, "Code"), SysJson.Str(e, "Name"), SysJson.Str(e, "CustomerName"), SysJson.Str(e, "DepartmentName"),
        SysJson.Str(e, "DateFrom"), SysJson.Str(e, "DateTo"), SysJson.Str(e, "KickOffDate"), SysJson.Str(e, "CreateDate"),
        SysJson.Str(e, "Status"), SysJson.Str(e, "StatusReality"), SysJson.Str(e, "Priority"),
        SysJson.Str(e, "ManageId"), SysJson.Str(e, "TenNguoiPhutrach"), SysJson.Str(e, "NguoiPhuTrachQLDA"), SysJson.Str(e, "EmployeeGroupId"),
        r.LastSeenAt, EmptyPlan));

    private SolutionItem ToSolution(SysRecord r) => WithRoot(r, e =>
    {
        // ProjectId on the solution itself is empty in real data; the link lives in ListProjectSolution[] (verified live).
        var links = new List<SolutionProjectLink>();
        if (SysJson.Prop(e, "ListProjectSolution") is { ValueKind: JsonValueKind.Array } arr)
            foreach (var l in arr.EnumerateArray())
                links.Add(new SolutionProjectLink(SysJson.Str(l, "ProjectId"), SysJson.Str(l, "ProjectCode"), SysJson.Str(l, "ProjectName")));
        var status = SysJson.Str(e, "Status"); var planDue = SysJson.Str(e, "PlanDueDate"); var actualDue = SysJson.Str(e, "ActualDueDate");
        var (state, days) = ProvisionalStatusRules.Solution(status, planDue, actualDue, clock.UtcNow,
            SysJson.Str(e, "CustomerRequirementId") is { } reqId && doneRequirements.Contains(reqId));
        return new SolutionItem(
            r.SysId, SysJson.Str(e, "Code"), SysJson.Str(e, "Name"), SysJson.Str(e, "CustomerName"),
            SysJson.Str(e, "ReceiverId"), SysJson.Str(e, "RecieverName"),   // sic
            status, SysJson.Str(e, "StatusLate"),
            SysJson.Str(e, "PlanStartDate"), planDue, SysJson.Str(e, "PlanFinishDate"),
            SysJson.Str(e, "ActualStartDate"), actualDue,
            SysJson.Str(e, "CustomerRequirementId"), SysJson.Str(e, "CustomerRequirementCode"), links, r.LastSeenAt, state, days);
    });

    private static readonly string[] DocFlagFields = ["Has2D", "Has3DSolution", "HasDMVT", "HasExplan", "HasFCM", "HasTSKT", "IsEnoughDocument"];

    private static SolutionExtra ToSolutionExtra(SysRecord r) => WithRoot(r, e => new SolutionExtra(
        SysJson.Str(e, "Description"), SysJson.Str(e, "EndCustomerName"), SysJson.Str(e, "PetitionerName"), SysJson.Str(e, "BusinessDomain"),
        SysJson.Str(e, "SolutionGroupName"), SysJson.Str(e, "SaleGroupName"), SysJson.Str(e, "SBUName"), SysJson.Str(e, "DepartmentName"),
        SysJson.Str(e, "TenPhongKinhDoanh"), SysJson.Str(e, "StartDate"), SysJson.Str(e, "FinishDate"),
        SysJson.Str(e, "TrangThaiDuyetDuToan"), SysJson.Str(e, "ApproveDocument"),
        DocFlagFields.Select(k => (k, v: SysJson.Str(e, k))).Where(x => x.v != null).ToDictionary(x => x.k, x => x.v!)));

    private static RequirementItem ToRequirement(SysRecord r) => WithRoot(r, e => new RequirementItem(
        r.SysId, SysJson.Str(e, "Code"), SysJson.Str(e, "Name"), SysJson.Str(e, "CustomerName"),
        SysJson.Str(e, "Reciever"), SysJson.Str(e, "RecieverName"), SysJson.Str(e, "Status"),
        SysJson.Str(e, "NgayKHCanBG"), SysJson.Str(e, "PlanFinishDate"), SysJson.Str(e, "ReceiptDate"),
        SysJson.Prop(e, "ListSolution") is { ValueKind: JsonValueKind.Array } ls ? ls.GetArrayLength() : 0, r.LastSeenAt));
}
