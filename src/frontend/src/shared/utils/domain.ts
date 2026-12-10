import type {
  Dataset, DueState, EmployeeView, Project, ProjectStatus, ProjectView, RollupFields,
  Solution, SolutionView, Task, TaskView,
} from "../types";
import { addDays, diffDays, eachDay, isWorkday, workdaysIn } from "./date";

/** Demo rule only (threshold TBD with Product Owner). */
export const HIGH_UTILIZATION_PCT = 90;
export const HOURS_PER_WORKDAY = 8;

/** Due state is derived ONLY from dates + completion. Never from InternalStatus. */
export function dueStateOf(t: Pick<Task, "status" | "plannedDue">, today: string): DueState {
  if (t.status === "Completed") return "Completed";
  const d = diffDays(t.plannedDue, today);
  return d < 0 ? "Overdue" : d === 0 ? "DueToday" : "NotDue";
}
export const daysOverdue = (t: Pick<Task, "status" | "plannedDue">, today: string) =>
  dueStateOf(t, today) === "Overdue" ? diffDays(today, t.plannedDue) : 0;

export interface PlannedAllocation { date: string; employeeId: string; projectId: string; taskId: string; hours: number }

/** Planned workload spread evenly over workdays between planned start and due. */
export function allocatePlanned(tasks: Task[], from: string, to: string): PlannedAllocation[] {
  const out: PlannedAllocation[] = [];
  for (const t of tasks) {
    let days = workdaysIn(t.plannedStart, t.plannedDue);
    if (days.length === 0) days = [t.plannedStart];
    const per = t.plannedHours / days.length;
    for (const d of days) if (d >= from && d <= to) out.push({ date: d, employeeId: t.assigneeId, projectId: t.projectId, taskId: t.id, hours: per });
  }
  return out;
}
export const capacityHours = (from: string, to: string) => workdaysIn(from, to).length * HOURS_PER_WORKDAY;

function rollup(tasks: Task[], today: string): RollupFields {
  const n = Math.max(1, tasks.length);
  const plannedStart = tasks.reduce((m, t) => (t.plannedStart < m ? t.plannedStart : m), tasks[0]?.plannedStart ?? today);
  const plannedEnd = tasks.reduce((m, t) => (t.plannedDue > m ? t.plannedDue : m), tasks[0]?.plannedDue ?? today);
  const starts = tasks.map((t) => t.actualStart).filter(Boolean) as string[];
  const allDone = tasks.length > 0 && tasks.every((t) => t.status === "Completed");
  const ends = tasks.map((t) => t.actualEnd).filter(Boolean) as string[];
  const progress = Math.round(tasks.reduce((s, t) => s + t.progress, 0) / n);
  const status: ProjectStatus = allDone ? "Completed" : tasks.every((t) => t.status === "NotStarted") ? "Planning" : "InProgress";
  const span = Math.max(1, diffDays(plannedEnd, plannedStart));
  const plannedProgress = status === "Completed" ? 100 : Math.max(0, Math.min(100, Math.round((100 * diffDays(today, plannedStart)) / span)));
  const overdueCount = tasks.filter((t) => dueStateOf(t, today) === "Overdue").length;
  // Demo risk rule (TBD): behind linear expectation by >=15 pts, or >=2 overdue tasks.
  const atRisk = status !== "Completed" && (plannedProgress - progress >= 15 || overdueCount >= 2);
  return {
    plannedStart, plannedEnd,
    actualStart: starts.length ? starts.sort()[0] : undefined,
    actualEnd: allDone && ends.length ? ends.sort().at(-1) : undefined,
    progress, plannedProgress, status, atRisk,
    taskCount: tasks.length, completedCount: tasks.filter((t) => t.status === "Completed").length, overdueCount,
  };
}

export interface Domain {
  today: string;
  dataset: Dataset;
  teamName: (id: string) => string;
  employeeById: Map<string, EmployeeView>;
  projectById: Map<string, ProjectView>;
  solutionById: Map<string, SolutionView>;
  taskById: Map<string, TaskView>;
  employees: EmployeeView[];
  projects: ProjectView[];
  solutions: SolutionView[];
  tasks: TaskView[];
}

/** Builds all derived views. `scopeEmployeeIds` null => whole department. */
export function buildDomain(ds: Dataset, today: string, scopeEmployeeIds: Set<string> | null): Domain {
  const teamMap = new Map(ds.teams.map((t) => [t.id, t]));
  const emp = new Map(ds.employees.map((e) => [e.id, e]));
  const teamName = (id: string) => teamMap.get(id)?.name ?? id;
  const projRaw = new Map(ds.projects.map((p) => [p.id, p]));
  const solRaw = new Map(ds.solutions.map((s) => [s.id, s]));

  const tasksByProject = new Map<string, Task[]>();
  const tasksBySolution = new Map<string, Task[]>();
  for (const t of ds.tasks) {
    (tasksByProject.get(t.projectId) ?? tasksByProject.set(t.projectId, []).get(t.projectId)!).push(t);
    (tasksBySolution.get(t.solutionId) ?? tasksBySolution.set(t.solutionId, []).get(t.solutionId)!).push(t);
  }

  const inScope = (id: string) => scopeEmployeeIds === null || scopeEmployeeIds.has(id);
  const taskViews: TaskView[] = ds.tasks.map((t) => {
    const p = projRaw.get(t.projectId)!, s = solRaw.get(t.solutionId)!, e = emp.get(t.assigneeId)!;
    return {
      ...t, dueState: dueStateOf(t, today), daysOverdue: daysOverdue(t, today),
      projectCode: p.code, projectName: p.name, solutionCode: s.code, solutionName: s.name,
      assigneeName: e.name, teamId: e.teamId, teamName: teamName(e.teamId),
    };
  });
  const taskById = new Map(taskViews.map((t) => [t.id, t]));
  const tasks = taskViews.filter((t) => inScope(t.assigneeId));

  const visibleProjectIds = new Set(tasks.map((t) => t.projectId));
  const visibleSolutionIds = new Set(tasks.map((t) => t.solutionId));

  const mkProject = (p: Project): ProjectView => ({
    ...p, ...rollup(tasksByProject.get(p.id) ?? [], today),
    teamName: teamName(p.teamId), managerName: emp.get(p.managerId)?.name ?? p.managerId,
    solutionCount: ds.solutions.filter((s) => s.projectId === p.id).length,
    memberIds: [...new Set((tasksByProject.get(p.id) ?? []).map((t) => t.assigneeId))],
  });
  const allProjects = ds.projects.map(mkProject);
  const projectById = new Map(allProjects.map((p) => [p.id, p]));
  const projects = allProjects.filter((p) => visibleProjectIds.has(p.id));

  const mkSolution = (s: Solution): SolutionView => {
    const p = projRaw.get(s.projectId)!;
    return {
      ...s, ...rollup(tasksBySolution.get(s.id) ?? [], today),
      projectCode: p.code, projectName: p.name, customer: p.customer,
      ownerName: emp.get(s.ownerId)?.name ?? s.ownerId, teamName: teamName(s.teamId),
    };
  };
  const allSolutions = ds.solutions.map(mkSolution);
  const solutionById = new Map(allSolutions.map((s) => [s.id, s]));
  const solutions = allSolutions.filter((s) => visibleSolutionIds.has(s.id));

  const winFrom = addDays(today, -29);
  const alloc = allocatePlanned(ds.tasks, winFrom, today);
  const cap = capacityHours(winFrom, today);
  const mkEmployee = (e: (typeof ds.employees)[number]): EmployeeView => {
    const mine = taskViews.filter((t) => t.assigneeId === e.id);
    const hrs = alloc.filter((a) => a.employeeId === e.id).reduce((s, a) => s + a.hours, 0);
    const util = Math.round((100 * hrs) / cap);
    const projectIds = [...new Set(mine.map((t) => t.projectId))];
    return {
      ...e, teamName: teamName(e.teamId), projectIds, projectCount: projectIds.length, taskCount: mine.length,
      inProgressCount: mine.filter((t) => t.status === "InProgress").length,
      overdueCount: mine.filter((t) => t.dueState === "Overdue").length,
      plannedHours30: Math.round(hrs), capacity30: cap, utilization: util, highWorkload: util >= HIGH_UTILIZATION_PCT,
    };
  };
  const allEmployees = ds.employees.map(mkEmployee);
  const employeeById = new Map(allEmployees.map((e) => [e.id, e]));
  const employees = allEmployees.filter((e) => inScope(e.id));

  return { today, dataset: ds, teamName, employeeById, projectById, solutionById, taskById, employees, projects, solutions, tasks };
}

export { eachDay, isWorkday };
