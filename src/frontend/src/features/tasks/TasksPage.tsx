import { useMemo } from "react";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable } from "../../shared/components/DataTable";
import { DateRangeFilter, FilterBar, SearchInput, Select, useUrlFilters } from "../../shared/components/filters";
import { PageHeader, Tabs } from "../../shared/components/ui";
import { DUE_STATE, TASK_STATUS, TASK_STATUS_ORDER } from "../../shared/utils/format";
import { taskColumns } from "./taskColumns";
import { useNavigate, useLocation } from "react-router-dom";

const KEYS = ["q", "project", "solution", "employee", "team", "status", "due", "from", "to", "tab"] as const;

export function TasksPage() {
  const d = useDomain();
  const nav = useNavigate();
  const loc = useLocation();
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const q = v.q.trim().toLowerCase();

  const base = useMemo(() => d.tasks.filter((t) =>
    (!q || t.name.toLowerCase().includes(q) || t.code.toLowerCase().includes(q)) &&
    (!v.project || t.projectId === v.project) && (!v.solution || t.solutionId === v.solution) &&
    (!v.employee || t.assigneeId === v.employee) && (!v.team || t.teamId === v.team) &&
    (!v.status || t.status === v.status) && (!v.due || t.dueState === v.due) &&
    (!v.from || t.plannedDue >= v.from) && (!v.to || t.plannedDue <= v.to)), [d.tasks, q, v.project, v.solution, v.employee, v.team, v.status, v.due, v.from, v.to]);

  const tab = v.tab || "all";
  const rows = base.filter((t) => tab === "all" || (tab === "overdue" ? t.dueState === "Overdue" : t.status === tab));
  const count = (id: string) => base.filter((t) => id === "all" || (id === "overdue" ? t.dueState === "Overdue" : t.status === id)).length;
  const tabs = [{ id: "all", label: "All Tasks", count: count("all") },
    ...TASK_STATUS_ORDER.map((s) => ({ id: s, label: TASK_STATUS[s].label, count: count(s) })),
    { id: "overdue", label: "Overdue", count: count("overdue") }];

  const projects = d.projects.map((p) => ({ value: p.id, label: `${p.code} – ${p.name}` }));
  const solutions = d.solutions.filter((s) => !v.project || s.projectId === v.project).map((s) => ({ value: s.id, label: `${s.code} – ${s.name}` }));
  const teamsInScope = [...new Map(d.employees.map((e) => [e.teamId, e.teamName])).entries()].map(([value, label]) => ({ value, label }));

  return (
    <>
      <PageHeader title="Theo dõi công việc" description="Danh sách công việc đọc từ dữ liệu mẫu. Mọi tương tác chỉ tác động lên giao diện, không ghi về SYS." />
      <Tabs tabs={tabs} value={tab} onChange={(t) => set({ tab: t === "all" ? "" : t })} />
      <FilterBar onReset={reset} active={active}>
        <SearchInput value={v.q} onChange={(x) => set({ q: x })} placeholder="Tìm mã / tên công việc" />
        <Select label="Dự án" value={v.project} onChange={(x) => set({ project: x, solution: "" })} options={projects} />
        <Select label="Giải pháp" value={v.solution} onChange={(x) => set({ solution: x })} options={solutions} />
        <Select label="Nhân sự" value={v.employee} onChange={(x) => set({ employee: x })} options={d.employees.map((e) => ({ value: e.id, label: e.name }))} />
        <Select label="Nhóm" value={v.team} onChange={(x) => set({ team: x })} options={teamsInScope} />
        <Select label="Trạng thái" value={v.status} onChange={(x) => set({ status: x })} options={TASK_STATUS_ORDER.map((s) => ({ value: s, label: TASK_STATUS[s].label }))} />
        <Select label="Due State" value={v.due} onChange={(x) => set({ due: x })} options={Object.entries(DUE_STATE).map(([k, m]) => ({ value: k, label: m.label }))} />
        <DateRangeFilter from={v.from} to={v.to} onChange={(f, t) => set({ from: f, to: t })} />
      </FilterBar>
      <div className="card flush">
        <DataTable columns={taskColumns("full")} rows={rows} rowKey={(t) => t.id} pageSize={10} csvName="tasks-sample-data" defaultSort={{ key: "plannedDue", dir: "asc" }}
          onRowClick={(t) => { const p = new URLSearchParams(loc.search); p.set("task", t.id); nav(`${loc.pathname}?${p}`); }} />
      </div>
    </>
  );
}
