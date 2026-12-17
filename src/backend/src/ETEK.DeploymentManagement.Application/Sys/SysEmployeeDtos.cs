namespace ETEK.DeploymentManagement.Application.Sys;

// EMPLOYEES = the SYS department employee list (page 'He so nang luc nhan vien') plus people who appear with a real SYS EMPLOYEE id
// (verified against the list on 2026-12-02): project.ManageId, solution.ReceiverId, customer_requirement.Reciever.
// It carries no working-status, department, team or role (unknown). Counts describe linked records and must not rank or rate people.
//
// PLAN ASSIGNEES are a DIFFERENT id space: plan items are assigned to SYS USER ACCOUNT ids (ListIdUserId / MainUserId). Real data shows
// 0 of 60 such ids match any employee id, and no UserId->EmployeeId mapping is known, so they are kept separate and never merged.

/// <summary>Records linked to one employee (by employee id). SolutionsOverdue uses the provisional state rules.</summary>
/// <summary>Projects = every project the person takes part in (manager + receiver of a solution of that project); ProjectsManaged = the ManageId subset.</summary>
public sealed record EmployeeLoad(int Projects, int Solutions, int Requirements, int SolutionsOverdue, int ProjectsManaged = 0);

/// <summary>InRoster = listed in the SYS department employee list; Code = SYS EmployeeCode.</summary>
public sealed record EmployeeItem(string Id, string? Name, IReadOnlyList<string> NameVariants, IReadOnlyList<string> Sources, EmployeeLoad Load, string? Code = null, bool InRoster = false);

/// <summary>Role is set for projects (e.g. 'Quản lý dự án', 'Nhận giải pháp'), joined with ' · ' when a person has several.</summary>
public sealed record EmployeeLink(string Id, string? Code, string? Name, string? State, string? Role = null);

public sealed record EmployeeGroupRef(string Id, string? Code, string? Name);

public sealed record EmployeeDetail(
    EmployeeItem Employee, IReadOnlyList<EmployeeLink> Projects, IReadOnlyList<EmployeeLink> Solutions, IReadOnlyList<EmployeeLink> Requirements,
    IReadOnlyList<EmployeeGroupRef>? Groups = null, EmployeeTimeline? Timeline = null);

/// <summary>One bar on a person's timeline. Kind: project | solution | requirement. From/To = yyyy-MM-dd; Basis names the SYS fields used.</summary>
public sealed record TimelineEntry(string Kind, string Id, string? Code, string? Name, string From, string To, string Basis, string? State, string? Role, string? RequirementCode = null);

/// <summary>How a person's projects, solutions and requirements overlap in time (descriptive only; no score).
/// ActiveToday = entries whose span contains today (Asia/Ho_Chi_Minh); PeakConcurrent = most entries overlapping one week (Monday start).
/// WithoutDates = linked items that lack one of the two dates and are therefore not drawn.</summary>
public sealed record EmployeeTimeline(string Today, IReadOnlyList<TimelineEntry> Entries, int WithoutDates, int ActiveToday, int PeakConcurrent, string? PeakWeek);

/// <summary>One person on a project page. Role: 'Quản lý dự án' (ManageId), 'Thành viên dự án (RoleName)' (SYS ProjectEmployee, From/To = StartTime/EndTime) joined with ' · '.</summary>
public sealed record ProjectMember(string EmployeeId, string? Name, string? Code, bool InRoster, string Role, DateTime? From = null, DateTime? To = null);

/// <summary>SysListed = people SYS lists on the project (ProjectEmployee); Members also holds the QLDA (ManageId) when SYS does not list them. The group is context only, its members are not participants (D-018).</summary>
public sealed record ProjectMembers(string ProjectId, string? GroupId, string? GroupCode, string? GroupName, IReadOnlyList<ProjectMember> Members, int SysListed = 0);

/// <summary>Plan items grouped by the SYS user account they are assigned to. PlanOpen = not done and not overdue.</summary>
public sealed record AssigneeLoad(int PlanItems, int PlanDone, int PlanOverdue, int PlanOpen, int PlanExcluded);

public sealed record AssigneeItem(string Id, string? Name, IReadOnlyList<string> NameVariants, AssigneeLoad Load);
