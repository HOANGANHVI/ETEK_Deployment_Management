import { useMemo } from "react";
import { useNavigate, useLocation } from "react-router-dom";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { FilterBar, Select, useUrlFilters } from "../../shared/components/filters";
import { KpiCard, PageHeader, ProgressBar, StatusBadge } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink, TaskLink } from "../../shared/components/links";
import { fmtDate } from "../../shared/utils/date";
import { overdueBucket } from "../../shared/utils/format";
import type { TaskView } from "../../shared/types";

const KEYS = ["bucket", "project", "employee", "team"] as const;

export function OverduePage() {
  const d = useDomain();
  const nav = useNavigate(), loc = useLocation();
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const all = useMemo(() => d.tasks.filter((t) => t.dueState === "Overdue"), [d.tasks]);
  const rows = all.filter((t) => (!v.bucket || overdueBucket(t.daysOverdue) === v.bucket) && (!v.project || t.projectId === v.project) && (!v.employee || t.assigneeId === v.employee) && (!v.team || t.teamId === v.team));
  const n = (b: string) => all.filter((t) => overdueBucket(t.daysOverdue) === b).length;
  const cols: Column<TaskView>[] = [
    { key: "task", header: "Công việc", sort: (t) => t.code, csv: (t) => `${t.code} ${t.name}`, render: (t) => <><TaskLink id={t.id}>{t.code}</TaskLink><div className="sub">{t.name}</div></> },
    { key: "project", header: "Dự án", sort: (t) => t.projectCode, csv: (t) => t.projectCode, render: (t) => <ProjectLink id={t.projectId}>{t.projectCode}</ProjectLink> },
    { key: "assignee", header: "Người phụ trách", sort: (t) => t.assigneeName, render: (t) => <EmployeeLink id={t.assigneeId}>{t.assigneeName}</EmployeeLink> },
    { key: "team", header: "Nhóm", sort: (t) => t.teamName, render: (t) => t.teamName },
    { key: "due", header: "Hạn kế hoạch", sort: (t) => t.plannedDue, csv: (t) => t.plannedDue, render: (t) => fmtDate(t.plannedDue) },
    { key: "days", header: "Số ngày quá hạn", sort: (t) => t.daysOverdue, align: "right", render: (t) => <b className={t.daysOverdue > 7 ? "t-red" : ""}>{t.daysOverdue}</b> },
    { key: "progress", header: "Tiến độ", sort: (t) => t.progress, render: (t) => <ProgressBar value={t.progress} tone="red" />, width: "140px" },
    { key: "priority", header: "Ưu tiên", sort: (t) => t.priority, csv: (t) => t.priority, render: (t) => <StatusBadge kind="priority" value={t.priority} /> },
  ];
  const q = (b: string) => `/overdue?bucket=${encodeURIComponent(b)}`;
  return (
    <>
      <PageHeader title="Công việc quá hạn" description="Quá hạn = đã qua hạn kế hoạch và chưa hoàn thành (theo ngày, Asia/Ho_Chi_Minh). Không suy ra từ InternalStatus." />
      <div className="kpi-row">
        <KpiCard label="Tổng quá hạn" value={all.length} tone="red" to="/overdue" />
        <KpiCard label="Quá hạn 1–3 ngày" value={n("1-3")} to={q("1-3")} />
        <KpiCard label="Quá hạn 4–7 ngày" value={n("4-7")} tone="amber" to={q("4-7")} />
        <KpiCard label="Quá hạn trên 7 ngày" value={n(">7")} tone="red" to={q(">7")} />
      </div>
      <FilterBar onReset={reset} active={active}>
        <Select label="Mức quá hạn" value={v.bucket} onChange={(x) => set({ bucket: x })} options={[{ value: "1-3", label: "1–3 ngày" }, { value: "4-7", label: "4–7 ngày" }, { value: ">7", label: "Trên 7 ngày" }]} />
        <Select label="Dự án" value={v.project} onChange={(x) => set({ project: x })} options={d.projects.map((p) => ({ value: p.id, label: p.code }))} />
        <Select label="Nhân sự" value={v.employee} onChange={(x) => set({ employee: x })} options={d.employees.map((e) => ({ value: e.id, label: e.name }))} />
        <Select label="Nhóm" value={v.team} onChange={(x) => set({ team: x })} options={[...new Map(d.employees.map((e) => [e.teamId, e.teamName])).entries()].map(([value, label]) => ({ value, label }))} />
      </FilterBar>
      <div className="card flush">
        <DataTable columns={cols} rows={rows} rowKey={(t) => t.id} csvName="overdue-sample-data" defaultSort={{ key: "days", dir: "desc" }} onRowClick={(t) => nav(`${loc.pathname}${loc.search}${loc.search ? "&" : "?"}task=${t.id}`)} emptyHint="Không có công việc quá hạn trong bộ lọc này." />
      </div>
      <p className="muted">Ưu tiên là trường dữ liệu mẫu (DEMO), chưa có định nghĩa chính thức từ SYS.</p>
    </>
  );
}
