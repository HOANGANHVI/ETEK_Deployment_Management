import type { Column } from "../../shared/components/DataTable";
import { ProgressBar, StatusBadge } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink, SolutionLink, TaskLink } from "../../shared/components/links";
import { fmtDate } from "../../shared/utils/date";
import type { TaskView } from "../../shared/types";

export type TaskCols = "full" | "compact";

export function taskColumns(variant: TaskCols = "full"): Column<TaskView>[] {
  const code: Column<TaskView> = { key: "code", header: "Mã CV", sort: (t) => t.code, render: (t) => <TaskLink id={t.id}>{t.code}</TaskLink> };
  const name: Column<TaskView> = { key: "name", header: "Tên công việc", sort: (t) => t.name, render: (t) => <span className="cell-wrap">{t.name}</span> };
  const project: Column<TaskView> = { key: "project", header: "Dự án", sort: (t) => t.projectCode, render: (t) => <ProjectLink id={t.projectId}>{t.projectCode}</ProjectLink> };
  const assignee: Column<TaskView> = { key: "assignee", header: "Người phụ trách", sort: (t) => t.assigneeName, render: (t) => <EmployeeLink id={t.assigneeId}>{t.assigneeName}</EmployeeLink> };
  const progress: Column<TaskView> = { key: "progress", header: "Tiến độ", sort: (t) => t.progress, render: (t) => <ProgressBar value={t.progress} />, width: "140px" };
  const status: Column<TaskView> = { key: "status", header: "Trạng thái", sort: (t) => t.status, csv: (t) => t.status, render: (t) => <StatusBadge kind="status" value={t.status} /> };
  const due: Column<TaskView> = { key: "due", header: "Due State", sort: (t) => t.dueState, csv: (t) => t.dueState, render: (t) => <StatusBadge kind="due" value={t.dueState} /> };
  const plannedDue: Column<TaskView> = { key: "plannedDue", header: "Hạn kế hoạch", sort: (t) => t.plannedDue, csv: (t) => t.plannedDue, render: (t) => fmtDate(t.plannedDue) };
  if (variant === "compact") return [code, name, assignee, plannedDue, progress, status, due];
  return [
    code, name, project,
    { key: "solution", header: "Giải pháp", sort: (t) => t.solutionCode, render: (t) => <SolutionLink id={t.solutionId}>{t.solutionCode}</SolutionLink> },
    assignee,
    { key: "team", header: "Nhóm", sort: (t) => t.teamName, render: (t) => t.teamName },
    { key: "plannedStart", header: "Bắt đầu KH", sort: (t) => t.plannedStart, csv: (t) => t.plannedStart, render: (t) => fmtDate(t.plannedStart) },
    plannedDue,
    { key: "actualStart", header: "Bắt đầu TT", sort: (t) => t.actualStart ?? "", csv: (t) => t.actualStart ?? "", render: (t) => fmtDate(t.actualStart) },
    { key: "actualEnd", header: "Kết thúc TT", sort: (t) => t.actualEnd ?? "", csv: (t) => t.actualEnd ?? "", render: (t) => fmtDate(t.actualEnd) },
    progress, status, due,
  ];
}
