import { createContext, useCallback, useContext, useEffect, useRef, useState } from "react";

/**
 * Typed client for the ETEK backend (/api/...). The browser never talks to SYS and holds no credentials.
 * Reads are GET. The only other calls: page refresh (backend re-reads SYS when stale), "sync now" and saving the SYS
 * account. The SYS password is sent once and never read back.
 * Status/date values arrive as RAW strings from SYS; their meaning is unconfirmed, so nothing here interprets them.
 */

export interface SyncRun {
  dataset: string; status: string; trigger: string; startedAt: string; finishedAt: string | null;
  pages: number; fetched: number; inserted: number; updated: number; unchanged: number; skippedNoId: number; duplicates: number;
  errorCode: string | null; errorMessage: string | null;
}
export interface DatasetStatus { dataset: string; recordCount: number; lastSuccessAt: string | null; lastRun: SyncRun | null }
export interface SourceStatus { source: string; enabled: boolean; configured: boolean; missingSettings: string[]; datasets: DatasetStatus[] }
export interface Paged<T> { items: T[]; page: number; pageSize: number; total: number }

export interface ProjectPlanSummary { total: number; done: number; inProgress: number; notStarted: number; overdue: number; excluded: number; state: string }
export interface ProjectItem {
  id: string; code: string | null; name: string | null; customerName: string | null; departmentName: string | null;
  dateFrom: string | null; dateTo: string | null; kickOffDate: string | null; createDate: string | null;
  statusRaw: string | null; statusRealityRaw: string | null; priorityRaw: string | null;
  manageId: string | null; managerName: string | null; qldaName: string | null; employeeGroupId: string | null; lastSyncedAt: string;
  plan: ProjectPlanSummary;
  employeeGroupName?: string | null;
}
export interface SolutionProjectLink { projectId: string | null; projectCode: string | null; projectName: string | null }
export interface SolutionExtra {
  description: string | null; endCustomerName: string | null; petitionerName: string | null; businessDomain: string | null;
  solutionGroupName: string | null; saleGroupName: string | null; sbuName: string | null; departmentName: string | null; salesDepartmentName: string | null;
  startDate: string | null; finishDate: string | null; estimateApprovalRaw: string | null; approveDocumentRaw: string | null; documentFlags: Record<string, string>;
}
export interface SolutionItem {
  id: string; code: string | null; name: string | null; customerName: string | null; receiverId: string | null; receiverName: string | null;
  statusRaw: string | null; statusLateRaw: string | null;
  planStartDate: string | null; planDueDate: string | null; planFinishDate: string | null; actualStartDate: string | null; actualDueDate: string | null;
  customerRequirementId: string | null; customerRequirementCode: string | null; projects: SolutionProjectLink[]; lastSyncedAt: string;
  state: string; daysOverdue: number;
  extra?: SolutionExtra | null;
}
export interface RequirementItem {
  id: string; code: string | null; name: string | null; customerName: string | null; receiverId: string | null; receiverName: string | null;
  statusRaw: string | null; ngayKHCanBG: string | null; planFinishDate: string | null; receiptDate: string | null; solutionCount: number; lastSyncedAt: string;
}
export interface PlanItem {
  id: string | null; parentId: string | null; level: number | null; planName: string | null; stageName: string | null; contractName: string | null; phaseName: string | null;
  responsiblePersonName: string | null; mainUserId: string | null; doneRatioRaw: string | null; statusRaw: string | null; internalStatusRaw: string | null;
  planStartDate: string | null; planDueDate: string | null; contractStartDate: string | null; contractDueDate: string | null; estimateTimeRaw: string | null;
  state: string; daysOverdue: number; parentName?: string | null;
  outline?: string | null; depth?: number; childCount?: number;
}
export interface EmployeeLoad { projects: number; solutions: number; requirements: number; solutionsOverdue: number; projectsManaged?: number }
export interface AssigneeLoad { planItems: number; planDone: number; planOverdue: number; planOpen: number; planExcluded: number }
export interface AssigneeItem { id: string; name: string | null; nameVariants: string[]; load: AssigneeLoad }
export interface EmployeeItem { id: string; name: string | null; nameVariants: string[]; sources: string[]; load: EmployeeLoad; code: string | null; inRoster: boolean }
export interface EmployeeLink { id: string; code: string | null; name: string | null; state: string | null; role?: string | null }
export interface RequirementDetail { requirement: RequirementItem; solutions: SolutionItem[] }
export interface EmployeeGroupRef { id: string; code: string | null; name: string | null }
export interface TimelineEntry { kind: "project" | "solution" | "requirement"; id: string; code: string | null; name: string | null; from: string; to: string; basis: string; state: string | null; role: string | null; requirementCode?: string | null }
export interface EmployeeTimeline { today: string; entries: TimelineEntry[]; withoutDates: number; activeToday: number; peakConcurrent: number; peakWeek: string | null }
export interface EmployeeDetail { employee: EmployeeItem; projects: EmployeeLink[]; solutions: EmployeeLink[]; requirements: EmployeeLink[]; groups?: EmployeeGroupRef[]; timeline?: EmployeeTimeline | null }
export interface ProjectMember { employeeId: string; name: string | null; code: string | null; inRoster: boolean; role: string; from?: string | null; to?: string | null }
export interface ProjectMembers { projectId: string; groupId: string | null; groupCode: string | null; groupName: string | null; members: ProjectMember[]; sysListed?: number }
export interface PlanItemRow { projectId: string; projectCode: string | null; projectName: string | null; item: PlanItem }
export interface ProjectPlan { projectId: string; lastSyncedAt: string; items: PlanItem[] }

export interface SummaryBucket { key: string; count: number }
export interface TimelineItem { id: string; code: string | null; name: string | null; dateFrom: string | null; dateTo: string | null; statusRaw: string | null; state: string }
export interface SysSummary {
  projects: number; solutions: number; requirements: number; planItems: number;
  projectsByStatus: SummaryBucket[]; projectsByStatusReality: SummaryBucket[]; projectsByPriority: SummaryBucket[]; projectsByDateToMonth: SummaryBucket[];
  solutionsByStatus: SummaryBucket[]; solutionsByPlanDueMonth: SummaryBucket[];
  requirementsByStatus: SummaryBucket[]; requirementsByNgayKHCanBGMonth: SummaryBucket[];
  planItemsByDoneRatio: SummaryBucket[]; planItemsByStatus: SummaryBucket[]; projectTimeline: TimelineItem[];
  projectsByState: SummaryBucket[]; solutionsByState: SummaryBucket[]; planItemsByState: SummaryBucket[]; ruleVersion: string;
  requirementsBySolutionCount?: SummaryBucket[]; solutionsByProjectLink?: SummaryBucket[]; planOverdueByProject?: SummaryBucket[];
}
export interface WorkloadWeek { weekStart: string; planned: number; unfinished: number; dueInWeek: number; dueUnfinished: number }
export interface AccountHistory { overdueEpisodes: number; itemsBecameOverdue: number; alreadyOverdueAtStart: number; doneOnTime: number; doneLate: number; doneBeforeTracking: number }
export interface AccountWorkload {
  id: string; name: string | null; leafItems: number; unfinished: number; overdue: number; completed: number; excluded: number; noDueDate: number;
  peakPlanned: number; peakWeekStart: string | null; thisWeekPlanned: number; weeksAboveThreshold: number | null; history: AccountHistory;
}
export interface WorkloadTracking { startedAt: string | null; itemsTracked: number }
export interface WorkloadOverview {
  today: string; windowFrom: string; windowTo: string; threshold: number | null; tracking: WorkloadTracking;
  departmentWeeks: WorkloadWeek[]; overdueAging: SummaryBucket[]; accounts: AccountWorkload[]; ruleVersion: string;
}
export interface AccountWorkloadDetail {
  account: AccountWorkload; weeks: WorkloadWeek[]; overdueAging: SummaryBucket[]; dueByMonth: SummaryBucket[]; threshold: number | null; tracking: WorkloadTracking; today: string;
}
export interface PeopleSummary {
  roster: number; other: number; rosterLinked: number; rosterUnlinked: number; rosterWithOverdueSolution: number;
  bySource: SummaryBucket[]; rosterBySolutionCount: SummaryBucket[]; rosterByRequirementCount: SummaryBucket[];
}
export interface AssigneeSummary { accounts: number; assignments: number; accountsWithOverdue: number; assignmentsByState: SummaryBucket[]; accountsByItemCount: SummaryBucket[] }

export type HrmTaskState = "Open" | "Overdue" | "Done";
export interface HrmTaskCounts { total: number; open: number; overdue: number; done: number }
export interface HrmTaskRow {
  hrmTaskId: string; code: string | null; title: string | null; taskType: string | null; statusText: string | null; state: HrmTaskState; startDate: string | null; dueDate: string | null;
  dueTime: string | null; estimatedHours: number | null; solutionCode: string | null; solutionName: string | null; prospectiveProjectCode: string | null; prospectiveProjectName: string | null; createdByName: string | null; workspaceName: string | null;
}
export interface HrmEmployeeTasks { linked: boolean; counts: HrmTaskCounts; lastImportedAt: string | null; items: HrmTaskRow[] }
export interface HrmWorkspaceImport { workspaces: number; withTasks: number; skipped: number; pages: number; fetched: number; added: number; updated: number; complete: boolean; stoppedBy: string | null }
export interface HrmTaskSummary { counts: HrmTaskCounts; assignees: number; linkedAssignees: number; lastImportedAt: string | null }
export interface HrmTaskImport { pages: number; fetched: number; added: number; updated: number; complete: boolean; stoppedBy: string | null }
export interface HrmDetail {
  kind: "task" | "meeting"; id: string; code: string | null; title: string | null;
  fields: { label: string; value: string }[]; texts: { label: string; text: string }[]; lists: { title: string; items: string[] }[];
}
export type HrmMeetingState = "Upcoming" | "Past" | "Cancelled";
export interface HrmMeetingCounts { total: number; upcoming: number; past: number; cancelled: number }
export interface HrmMeetingRow {
  hrmMeetingId: string; code: string | null; name: string | null; typeName: string | null; statusName: string | null; state: HrmMeetingState; startDate: string | null; startTime: string | null;
  endDate: string | null; endTime: string | null; durationMinutes: number | null; location: string | null; roomName: string | null; customerName: string | null; creator: string | null;
  role: string | null; attendanceStatus: string | null; memberCount: number;
}
export interface HrmEmployeeMeetings { linked: boolean; counts: HrmMeetingCounts; lastImportedAt: string | null; items: HrmMeetingRow[] }
export interface HrmMeetingSummary { counts: HrmMeetingCounts; participants: number; linkedParticipants: number; lastImportedAt: string | null }
export interface HrmTokenStatus { configured: boolean; source: "app" | "env" | "none"; updatedAt: string | null; rejected: boolean; canSave: boolean }
export interface SysAccount { username: string; source: "app" | "env"; hasPassword: boolean; updatedAt: string | null; rejected: string | null; canSave: boolean }
export interface RefreshResult { changed: boolean; error: string | null }

export interface ReportBars { title: string; series: string[]; rows: { label: string; values: number[] }[]; kind?: "column" | "stacked" | "funnel" | "donut" | "stages" }
export interface ReportTable { title: string; columns: string[]; rows: string[][] }
export interface ReportSection { title: string; kpis: { label: string; value: string; tone: string }[]; charts: ReportBars[]; tables: ReportTable[] }
export interface OnePageReport { title: string; year: number; week: number; today: string; departments: { id: string; name: string; requirements: number; selected: boolean }[]; sections: ReportSection[]; warnings?: string[] | null }

const reportQuery = (year?: number, receive?: string[]) => {
  const q = new URLSearchParams();
  if (year) q.set("year", String(year));
  for (const id of receive ?? []) q.append("receive", id);
  return q.size ? `?${q}` : "";
};

export type HrmLinkStatus = "Proposed" | "Approved" | "Rejected" | "Ambiguous" | "Unmatched";
export interface HrmCandidate { id: string; name: string | null }
export interface HrmLinkRow { hrmEmployeeId: string; hrmName: string | null; status: HrmLinkStatus; sysEmployeeId: string | null; sysName: string | null; sysCode: string | null; candidates: HrmCandidate[]; decidedAt: string | null; decidedBy: string | null }
export interface HrmLinkSummary { total: number; proposed: number; approved: number; rejected: number; ambiguous: number; unmatched: number }
export interface HrmLinkList { summary: HrmLinkSummary; items: HrmLinkRow[] }

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message); }
}

async function send<T>(method: "POST" | "PUT", path: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { Accept: "application/json", "X-ETEK-UI": "1" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  let res: Response;
  try { res = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) }); }
  catch { throw new ApiError(0, "Không kết nối được ETEK Backend. Kiểm tra API đã chạy chưa."); }
  if (!res.ok) {
    let detail = "";
    try { const p = await res.json(); detail = p.detail ?? p.title ?? ""; } catch { /* non-JSON error body */ }
    throw new ApiError(res.status, `HTTP ${res.status}${detail ? ` – ${detail}` : ""}`);
  }
  return (await res.json()) as T;
}

async function get<T>(path: string, params?: Record<string, string | number | boolean | undefined>): Promise<T> {
  const qs = new URLSearchParams();
  for (const [k, v] of Object.entries(params ?? {})) if (v !== undefined && v !== "") qs.set(k, String(v));
  const url = qs.size ? `${path}?${qs}` : path;
  let res: Response;
  try { res = await fetch(url, { headers: { Accept: "application/json" } }); }
  catch { throw new ApiError(0, "Không kết nối được ETEK Backend. Kiểm tra API đã chạy chưa."); }
  if (!res.ok) {
    let detail = "";
    try { const p = await res.json(); detail = p.detail ?? p.title ?? ""; } catch { /* non-JSON error body */ }
    const down = [502, 503, 504].includes(res.status) ? "ETEK Backend không phản hồi. " : "";
    throw new ApiError(res.status, `${down}HTTP ${res.status}${detail ? ` – ${detail}` : ""}`);
  }
  return (await res.json()) as T;
}

export const sysApi = {
  onePage: (year?: number, receive?: string[]) => get<OnePageReport>("/api/sys/report/one-page" + reportQuery(year, receive)),
  onePageExcelUrl: (year?: number, receive?: string[]) => "/api/sys/report/one-page.xlsx" + reportQuery(year, receive),
  refresh: (page: string, id?: string) => send<RefreshResult>("POST", `/api/sys/refresh?page=${page}${id ? `&id=${encodeURIComponent(id)}` : ""}`),
  account: () => get<SysAccount>("/api/sys-account"),
  saveAccount: (username: string, password: string) => send<{ ok: boolean; error: string | null }>("PUT", "/api/sys-account", { username, password }),
  syncNow: () => send<SyncRun[]>("POST", "/api/sys/sync-now"),
  source: () => get<SourceStatus>("/api/source"),
  hrmLinks: () => get<HrmLinkList>("/api/hrm/employee-links"),
  hrmPropose: (employees: { id: string; name: string }[]) => send<HrmLinkSummary>("POST", "/api/hrm/employee-links/propose", { employees }),
  hrmToken: () => get<HrmTokenStatus>("/api/hrm/token"),
  hrmSaveToken: (token: string) => send<HrmTokenStatus>("PUT", "/api/hrm/token", { token }),
  hrmTasks: (sysEmployeeId: string) => get<HrmEmployeeTasks>("/api/hrm/tasks", { sysEmployeeId }),
  hrmTaskDetail: (id: string) => get<HrmDetail>(`/api/hrm/tasks/${encodeURIComponent(id)}/detail`),
  hrmMeetingDetail: (id: string) => get<HrmDetail>(`/api/hrm/meetings/${encodeURIComponent(id)}/detail`),
  hrmTaskSummary: () => get<HrmTaskSummary>("/api/hrm/tasks/summary"),
  hrmImportWorkspaces: () => send<HrmWorkspaceImport>("POST", "/api/hrm/workspaces/import"),
  hrmImportTasks: () => send<HrmTaskImport>("POST", "/api/hrm/tasks/import"),
  hrmMeetings: (sysEmployeeId: string) => get<HrmEmployeeMeetings>("/api/hrm/meetings", { sysEmployeeId }),
  hrmMeetingSummary: () => get<HrmMeetingSummary>("/api/hrm/meetings/summary"),
  hrmImportMeetings: () => send<HrmTaskImport>("POST", "/api/hrm/meetings/import"),
  hrmImport: () => send<HrmLinkSummary>("POST", "/api/hrm/employee-links/import-from-hrm"),
  hrmApprove: (hrmId: string, sysEmployeeId?: string) => send<HrmLinkRow>("POST", `/api/hrm/employee-links/${encodeURIComponent(hrmId)}/approve`, { sysEmployeeId: sysEmployeeId ?? null }),
  hrmReject: (hrmId: string) => send<HrmLinkRow>("POST", `/api/hrm/employee-links/${encodeURIComponent(hrmId)}/reject`),
  employees: (p: { q?: string; page?: number; pageSize?: number; dir?: string; roster?: boolean }) => get<Paged<EmployeeItem>>("/api/sys/employees", p),
  employee: (id: string) => get<EmployeeDetail>(`/api/sys/employees/${encodeURIComponent(id)}`),
  planAssignees: (p: { q?: string; page?: number; pageSize?: number; dir?: string }) => get<Paged<AssigneeItem>>("/api/sys/plan-assignees", p),
  planItems: (p: { q?: string; state?: string; projectId?: string; assigneeId?: string; page?: number; pageSize?: number; sort?: string; dir?: string }) => get<Paged<PlanItemRow>>("/api/sys/plan-items", p),
  summary: () => get<SysSummary>("/api/sys/summary"),
  workload: (weeksBack = 8, weeksAhead = 16) => get<WorkloadOverview>("/api/sys/workload", { weeksBack, weeksAhead }),
  workloadAccount: (id: string, weeksBack = 8, weeksAhead = 16) => get<AccountWorkloadDetail>(`/api/sys/workload/${encodeURIComponent(id)}`, { weeksBack, weeksAhead }),
  peopleSummary: () => get<PeopleSummary>("/api/sys/employees/summary"),
  assigneeSummary: () => get<AssigneeSummary>("/api/sys/plan-assignees/summary"),
  runs: (limit = 50) => get<SyncRun[]>("/api/sync/runs", { limit }),
  projects: (p: { q?: string; page?: number; pageSize?: number; sort?: string; dir?: string; status?: string; state?: string }) => get<Paged<ProjectItem>>("/api/sys/projects", p),
  project: (id: string) => get<ProjectItem>(`/api/sys/projects/${encodeURIComponent(id)}`),
  projectMembers: (id: string) => get<ProjectMembers>(`/api/sys/projects/${encodeURIComponent(id)}/members`),
  projectPlan: (id: string) => get<ProjectPlan>(`/api/sys/projects/${encodeURIComponent(id)}/plan`),
  solutions: (p: { q?: string; projectId?: string; page?: number; pageSize?: number; sort?: string; dir?: string; status?: string; state?: string }) => get<Paged<SolutionItem>>("/api/sys/solutions", p),
  solution: (id: string) => get<SolutionItem>(`/api/sys/solutions/${encodeURIComponent(id)}`),
  requirement: (id: string) => get<RequirementDetail>(`/api/sys/customer-requirements/${encodeURIComponent(id)}`),
  requirements: (p: { q?: string; page?: number; pageSize?: number; sort?: string; dir?: string; status?: string }) => get<Paged<RequirementItem>>("/api/sys/customer-requirements", p),
};

export interface Async<T> { data: T | null; error: ApiError | null; loading: boolean; reload: () => void }

/** Bumped after a page refresh brought new data: every useAsync below re-reads without blanking the screen. */
export const DataVersion = createContext(0);

/** Minimal fetch hook: keeps no stale data across dependency changes and never fabricates a value on error. */
export function useAsync<T>(fn: () => Promise<T>, deps: unknown[]): Async<T> {
  const [state, setState] = useState<{ data: T | null; error: ApiError | null; loading: boolean }>({ data: null, error: null, loading: true });
  const [tick, setTick] = useState(0);
  const version = useContext(DataVersion);
  const seenVersion = useRef(version);
  useEffect(() => {
    let alive = true;
    const silent = seenVersion.current !== version;
    seenVersion.current = version;
    if (!silent) setState({ data: null, error: null, loading: true });
    fn().then((data) => alive && setState({ data, error: null, loading: false }))
      .catch((e) => alive && setState({ data: null, error: e instanceof ApiError ? e : new ApiError(0, String(e?.message ?? e)), loading: false }));
    return () => { alive = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [...deps, tick, version]);
  return { ...state, reload: useCallback(() => setTick((t) => t + 1), []) };
}

// ---- display helpers (no interpretation of SYS semantics) ----

/** SYS date strings are shown as given (date part only); timezone/semantics of these fields are unconfirmed. */
export function sysDate(raw: string | null | undefined): string {
  if (!raw) return "—";
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(raw);
  return m ? `${m[3]}/${m[2]}/${m[1]}` : raw;
}

/** Instants produced by ETEK itself (UTC ISO) are shown in Asia/Ho_Chi_Minh. */
export function instantVn(iso: string | null | undefined): string {
  if (!iso) return "—";
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? iso : d.toLocaleString("vi-VN", { timeZone: "Asia/Ho_Chi_Minh", hour12: false });
}

export const DATASET_LABEL: Record<string, string> = {
  project: "Dự án", solution: "Giải pháp", project_plan: "Kế hoạch dự án (plan)", customer_requirement: "Yêu cầu khách hàng", employee: "Danh sách nhân viên phòng", employee_group: "Danh sách nhóm nhân viên", project_employee: "Nhân sự tham gia dự án", yckh_funnel: "Phễu giá trị YCKH",
};
