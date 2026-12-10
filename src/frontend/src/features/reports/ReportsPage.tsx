import { useState } from "react";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { FilterBar, Select } from "../../shared/components/filters";
import { Card, PageHeader, ProgressBar, StatusBadge, Tabs } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink, TaskLink } from "../../shared/components/links";
import { diffDays, fmtDate } from "../../shared/utils/date";
import type { EmployeeView, ProjectView, TaskView } from "../../shared/types";

type Rep = "project" | "workload" | "overdue" | "completion";

export function ReportsPage() {
  const d = useDomain();
  const [rep, setRep] = useState<Rep>("project");
  const [team, setTeam] = useState("");
  const [project, setProject] = useState("");
  const teams = [...new Map(d.employees.map((e) => [e.teamId, e.teamName])).entries()].map(([value, label]) => ({ value, label }));

  const projects = d.projects.filter((p) => (!team || p.teamId === team) && (!project || p.id === project));
  const emps = d.employees.filter((e) => (!team || e.teamId === team) && (!project || e.projectIds.includes(project)));
  const taskOk = (t: TaskView) => (!team || t.teamId === team) && (!project || t.projectId === project);
  const overdue = d.tasks.filter((t) => t.dueState === "Overdue" && taskOk(t));
  const done = d.tasks.filter((t) => t.status === "Completed" && taskOk(t));

  const pCols: Column<ProjectView>[] = [
    { key: "c", header: "Mã dự án", sort: (p) => p.code, render: (p) => <ProjectLink id={p.id}>{p.code}</ProjectLink> },
    { key: "n", header: "Tên dự án", sort: (p) => p.name, render: (p) => p.name },
    { key: "t", header: "Nhóm", sort: (p) => p.teamName, render: (p) => p.teamName },
    { key: "s", header: "Trạng thái", sort: (p) => p.status, csv: (p) => p.status, render: (p) => <StatusBadge kind="project" value={p.status} /> },
    { key: "pr", header: "Tiến độ thực tế", sort: (p) => p.progress, csv: (p) => `${p.progress}%`, render: (p) => <ProgressBar value={p.progress} />, width: "140px" },
    { key: "pp", header: "Kỳ vọng (demo)", sort: (p) => p.plannedProgress, csv: (p) => `${p.plannedProgress}%`, align: "right", render: (p) => `${p.plannedProgress}%` },
    { key: "tk", header: "CV (hoàn thành/tổng)", sort: (p) => p.taskCount, csv: (p) => `${p.completedCount}/${p.taskCount}`, align: "right", render: (p) => `${p.completedCount}/${p.taskCount}` },
    { key: "od", header: "Quá hạn", sort: (p) => p.overdueCount, align: "right", render: (p) => p.overdueCount },
    { key: "r", header: "Nguy cơ chậm", sort: (p) => (p.atRisk ? 1 : 0), csv: (p) => (p.atRisk ? "Có" : "Không"), render: (p) => (p.atRisk ? "Có" : "Không") },
  ];
  const eCols: Column<EmployeeView>[] = [
    { key: "n", header: "Nhân sự", sort: (e) => e.name, render: (e) => <EmployeeLink id={e.id}>{e.name}</EmployeeLink> },
    { key: "t", header: "Nhóm", sort: (e) => e.teamName, render: (e) => e.teamName },
    { key: "pj", header: "Số dự án", sort: (e) => e.projectCount, align: "right", render: (e) => e.projectCount },
    { key: "tk", header: "Tổng CV", sort: (e) => e.taskCount, align: "right", render: (e) => e.taskCount },
    { key: "ph", header: "Planned 30 ngày (giờ)", sort: (e) => e.plannedHours30, align: "right", render: (e) => e.plannedHours30 },
    { key: "cp", header: "Capacity (giờ)", sort: (e) => e.capacity30, align: "right", render: (e) => e.capacity30 },
    { key: "u", header: "Utilization", sort: (e) => e.utilization, csv: (e) => `${e.utilization}%`, align: "right", render: (e) => `${e.utilization}%` },
  ];
  const oCols: Column<TaskView>[] = [
    { key: "c", header: "Mã CV", sort: (t) => t.code, render: (t) => <TaskLink id={t.id}>{t.code}</TaskLink> },
    { key: "n", header: "Tên", sort: (t) => t.name, render: (t) => t.name },
    { key: "p", header: "Dự án", sort: (t) => t.projectCode, render: (t) => t.projectCode },
    { key: "a", header: "Người phụ trách", sort: (t) => t.assigneeName, render: (t) => t.assigneeName },
    { key: "due", header: "Hạn KH", sort: (t) => t.plannedDue, csv: (t) => t.plannedDue, render: (t) => fmtDate(t.plannedDue) },
    { key: "days", header: "Ngày quá hạn", sort: (t) => t.daysOverdue, align: "right", render: (t) => t.daysOverdue },
    { key: "pr", header: "Tiến độ", sort: (t) => t.progress, csv: (t) => `${t.progress}%`, render: (t) => `${t.progress}%` },
  ];
  const cCols: Column<TaskView>[] = [
    { key: "c", header: "Mã CV", sort: (t) => t.code, render: (t) => <TaskLink id={t.id}>{t.code}</TaskLink> },
    { key: "n", header: "Tên", sort: (t) => t.name, render: (t) => t.name },
    { key: "p", header: "Dự án", sort: (t) => t.projectCode, render: (t) => t.projectCode },
    { key: "a", header: "Người phụ trách", sort: (t) => t.assigneeName, render: (t) => t.assigneeName },
    { key: "due", header: "Hạn KH", sort: (t) => t.plannedDue, csv: (t) => t.plannedDue, render: (t) => fmtDate(t.plannedDue) },
    { key: "end", header: "Kết thúc thực tế", sort: (t) => t.actualEnd ?? "", csv: (t) => t.actualEnd ?? "", render: (t) => fmtDate(t.actualEnd) },
    { key: "delta", header: "Chênh lệch (ngày)", sort: (t) => (t.actualEnd ? diffDays(t.actualEnd, t.plannedDue) : 0), csv: (t) => (t.actualEnd ? diffDays(t.actualEnd, t.plannedDue) : ""), align: "right",
      render: (t) => { if (!t.actualEnd) return "—"; const x = diffDays(t.actualEnd, t.plannedDue); return <span className={x > 0 ? "t-red" : "t-green"}>{x > 0 ? `+${x} (trễ)` : x < 0 ? `${x} (sớm)` : "đúng hạn"}</span>; } },
  ];
  const onTime = done.filter((t) => t.actualEnd && diffDays(t.actualEnd, t.plannedDue) <= 0).length;

  return (
    <>
      <PageHeader title="Báo cáo" description="Báo cáo dựng từ dữ liệu mẫu; có thể lọc và xuất CSV (UTF-8)." />
      <Tabs<Rep> value={rep} onChange={setRep} tabs={[
        { id: "project", label: "Project Progress", count: projects.length }, { id: "workload", label: "Employee Workload", count: emps.length },
        { id: "overdue", label: "Overdue Tasks", count: overdue.length }, { id: "completion", label: "Task Completion", count: done.length }]} />
      <FilterBar onReset={() => { setTeam(""); setProject(""); }} active={!!team || !!project}>
        <Select label="Nhóm" value={team} onChange={setTeam} options={teams} />
        <Select label="Dự án" value={project} onChange={setProject} options={d.projects.map((p) => ({ value: p.id, label: p.code }))} />
      </FilterBar>
      {rep === "completion" && <p className="notice">{done.length} công việc hoàn thành, trong đó {onTime} đúng hoặc sớm hạn kế hoạch ({done.length ? Math.round((100 * onTime) / done.length) : 0}%). Chỉ số này mô tả kế hoạch, không dùng để đánh giá cá nhân.</p>}
      <Card className="flush-card">
        {rep === "project" && <DataTable columns={pCols} rows={projects} rowKey={(p) => p.id} csvName="report-project-progress-sample-data" defaultSort={{ key: "pr", dir: "asc" }} />}
        {rep === "workload" && <DataTable columns={eCols} rows={emps} rowKey={(e) => e.id} csvName="report-employee-workload-sample-data" defaultSort={{ key: "u", dir: "desc" }} />}
        {rep === "overdue" && <DataTable columns={oCols} rows={overdue} rowKey={(t) => t.id} csvName="report-overdue-tasks-sample-data" defaultSort={{ key: "days", dir: "desc" }} />}
        {rep === "completion" && <DataTable columns={cCols} rows={done} rowKey={(t) => t.id} csvName="report-task-completion-sample-data" defaultSort={{ key: "end", dir: "desc" }} />}
      </Card>
    </>
  );
}
