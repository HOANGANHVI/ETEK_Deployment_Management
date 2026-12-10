// Domain types for the DEMO frontend. All data is SAMPLE DATA; SYS is never contacted.

export type TaskStatus = "NotStarted" | "InProgress" | "Waiting" | "Review" | "Completed";
export type DueState = "NotDue" | "DueToday" | "Overdue" | "Completed";
export type ProjectStatus = "Planning" | "InProgress" | "Completed";
export type Priority = "High" | "Medium" | "Low";
export type Role = "DepartmentHead" | "TeamLead" | "Employee";
export type EntityType = "task" | "project" | "employee" | "solution";
export type NotificationKind = "DueSoon" | "Overdue" | "ProjectDelay" | "NewTask" | "System";

export interface Team { id: string; name: string; leadId: string }
export interface Employee { id: string; code: string; name: string; teamId: string; position: string }
export interface Project { id: string; code: string; name: string; customer: string; managerId: string; teamId: string }
export interface Solution { id: string; code: string; name: string; projectId: string; ownerId: string; teamId: string }

export interface Task {
  id: string; code: string; name: string;
  projectId: string; solutionId: string; assigneeId: string;
  plannedStart: string; plannedDue: string;       // YYYY-MM-DD (Asia/Ho_Chi_Minh)
  actualStart?: string; actualEnd?: string;
  progress: number; status: TaskStatus; priority: Priority;
  plannedHours: number;                            // planned workload (separate from diary)
}

/** Work diary = reported time. NOT asserted to be complete or verified actual effort. */
export interface DiaryEntry { id: string; taskId: string; employeeId: string; date: string; hours: number; note: string }

export interface AppNotification {
  id: string; kind: NotificationKind; title: string; body: string; createdAt: string;
  entity: { type: EntityType; id: string } | null;
}

export interface Dataset {
  label: "SAMPLE DATA";
  generatedForDate: string;
  teams: Team[]; employees: Employee[]; projects: Project[]; solutions: Solution[];
  tasks: Task[]; diary: DiaryEntry[]; notifications: AppNotification[];
}

// ---- Derived views ----
export interface TaskView extends Task {
  dueState: DueState; daysOverdue: number;
  projectCode: string; projectName: string; solutionCode: string; solutionName: string;
  assigneeName: string; teamId: string; teamName: string;
}
export interface RollupFields {
  plannedStart: string; plannedEnd: string; actualStart?: string; actualEnd?: string;
  progress: number; plannedProgress: number; status: ProjectStatus; atRisk: boolean;
  taskCount: number; completedCount: number; overdueCount: number;
}
export interface ProjectView extends Project, RollupFields {
  teamName: string; managerName: string; solutionCount: number; memberIds: string[];
}
export interface SolutionView extends Solution, RollupFields {
  projectCode: string; projectName: string; customer: string; ownerName: string; teamName: string;
}
export interface EmployeeView extends Employee {
  teamName: string; projectIds: string[]; projectCount: number; taskCount: number;
  inProgressCount: number; overdueCount: number;
  plannedHours30: number; capacity30: number; utilization: number; highWorkload: boolean;
}
