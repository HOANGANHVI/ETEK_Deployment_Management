import { useMemo } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { FilterBar, SearchInput, Select, useUrlFilters } from "../../shared/components/filters";
import { Badge, Card, EmptyState, KpiCard, PageHeader, ProgressBar, StatusBadge } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink } from "../../shared/components/links";
import { taskColumns } from "../tasks/taskColumns";
import { fmtDate } from "../../shared/utils/date";
import { PROJECT_STATUS } from "../../shared/utils/format";
import type { SolutionView } from "../../shared/types";

const KEYS = ["q", "project", "owner", "team", "status"] as const;

export function SolutionsPage() {
  const d = useDomain();
  const nav = useNavigate();
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const q = v.q.trim().toLowerCase();
  const rows = useMemo(() => d.solutions.filter((s) =>
    (!q || s.name.toLowerCase().includes(q) || s.code.toLowerCase().includes(q)) && (!v.project || s.projectId === v.project) &&
    (!v.owner || s.ownerId === v.owner) && (!v.team || s.teamId === v.team) && (!v.status || s.status === v.status)), [d.solutions, q, v.project, v.owner, v.team, v.status]);
  const cols: Column<SolutionView>[] = [
    { key: "code", header: "Solution Code", sort: (s) => s.code, render: (s) => <Link className="ent-link" to={`/solutions/${s.id}`}>{s.code}</Link> },
    { key: "name", header: "Solution Name", sort: (s) => s.name, render: (s) => s.name },
    { key: "project", header: "Project", sort: (s) => s.projectCode, render: (s) => <ProjectLink id={s.projectId}>{s.projectCode}</ProjectLink> },
    { key: "cust", header: "Customer", sort: (s) => s.customer, render: (s) => s.customer },
    { key: "owner", header: "Owner", sort: (s) => s.ownerName, render: (s) => <EmployeeLink id={s.ownerId}>{s.ownerName}</EmployeeLink> },
    { key: "team", header: "Team", sort: (s) => s.teamName, render: (s) => s.teamName },
    { key: "ps", header: "Planned Start", sort: (s) => s.plannedStart, csv: (s) => s.plannedStart, render: (s) => fmtDate(s.plannedStart) },
    { key: "pd", header: "Planned Due", sort: (s) => s.plannedEnd, csv: (s) => s.plannedEnd, render: (s) => fmtDate(s.plannedEnd) },
    { key: "as", header: "Actual Start", sort: (s) => s.actualStart ?? "", csv: (s) => s.actualStart ?? "", render: (s) => fmtDate(s.actualStart) },
    { key: "ad", header: "Actual Due", sort: (s) => s.actualEnd ?? "", csv: (s) => s.actualEnd ?? "", render: (s) => fmtDate(s.actualEnd) },
    { key: "prog", header: "Progress", sort: (s) => s.progress, csv: (s) => `${s.progress}%`, render: (s) => <ProgressBar value={s.progress} />, width: "140px" },
    { key: "st", header: "Status", sort: (s) => s.status, csv: (s) => s.status, render: (s) => <StatusBadge kind="project" value={s.status} /> },
  ];
  const owners = [...new Map(d.solutions.map((s) => [s.ownerId, s.ownerName])).entries()].map(([value, label]) => ({ value, label }));
  const teams = [...new Map(d.solutions.map((s) => [s.teamId, s.teamName])).entries()].map(([value, label]) => ({ value, label }));
  return (
    <>
      <PageHeader title="Giải pháp" description="Giải pháp thuộc dự án. Tiến độ tính từ các công việc liên quan." />
      <div className="kpi-row">
        <KpiCard label="Tổng giải pháp" value={d.solutions.length} to="/solutions" />
        <KpiCard label="Đang thực hiện" value={d.solutions.filter((s) => s.status === "InProgress").length} tone="blue" to="/solutions?status=InProgress" />
        <KpiCard label="Hoàn thành" value={d.solutions.filter((s) => s.status === "Completed").length} tone="green" to="/solutions?status=Completed" />
        <KpiCard label="Có CV quá hạn" value={d.solutions.filter((s) => s.overdueCount > 0).length} tone="red" />
      </div>
      <FilterBar onReset={reset} active={active}>
        <SearchInput value={v.q} onChange={(x) => set({ q: x })} placeholder="Tìm mã / tên giải pháp" />
        <Select label="Project" value={v.project} onChange={(x) => set({ project: x })} options={d.projects.map((p) => ({ value: p.id, label: p.code }))} />
        <Select label="Owner" value={v.owner} onChange={(x) => set({ owner: x })} options={owners} />
        <Select label="Team" value={v.team} onChange={(x) => set({ team: x })} options={teams} />
        <Select label="Status" value={v.status} onChange={(x) => set({ status: x })} options={Object.entries(PROJECT_STATUS).map(([k, m]) => ({ value: k, label: m.label }))} />
      </FilterBar>
      <div className="card flush"><DataTable columns={cols} rows={rows} rowKey={(s) => s.id} csvName="solutions-sample-data" onRowClick={(s) => nav(`/solutions/${s.id}`)} defaultSort={{ key: "code", dir: "asc" }} /></div>
    </>
  );
}

export function SolutionDetailPage() {
  const d = useDomain();
  const { id = "" } = useParams();
  const s = d.solutions.find((x) => x.id === id);
  if (!s) return <><PageHeader title="Không tìm thấy giải pháp" /><EmptyState title="Giải pháp không tồn tại hoặc nằm ngoài phạm vi vai trò hiện tại" /><Link className="btn" to="/solutions">Về danh sách</Link></>;
  const tasks = d.tasks.filter((t) => t.solutionId === s.id);
  return (
    <>
      <PageHeader title={s.name} description={`${s.code} · SAMPLE DATA`} actions={<Link className="btn" to="/solutions">← Danh sách</Link>} />
      <div className="chips"><StatusBadge kind="project" value={s.status} />{s.atRisk && <Badge tone="red">Nguy cơ chậm</Badge>}</div>
      <div className="kpi-row">
        <KpiCard label="Tiến độ" value={`${s.progress}%`} hint={`Kỳ vọng ${s.plannedProgress}%`} />
        <KpiCard label="Công việc" value={`${s.completedCount}/${s.taskCount}`} hint="hoàn thành / tổng" />
        <KpiCard label="Quá hạn" value={s.overdueCount} tone={s.overdueCount ? "red" : undefined} />
      </div>
      <div className="grid-2">
        <Card title="Thông tin giải pháp"><dl className="dl">
          <dt>Dự án</dt><dd><ProjectLink id={s.projectId}>{s.projectCode} – {s.projectName}</ProjectLink></dd><dt>Khách hàng</dt><dd>{s.customer}</dd>
          <dt>Owner</dt><dd><EmployeeLink id={s.ownerId}>{s.ownerName}</EmployeeLink></dd><dt>Nhóm</dt><dd>{s.teamName}</dd></dl></Card>
        <Card title="Kế hoạch / thực tế"><table className="mini"><thead><tr><th></th><th>Bắt đầu</th><th>Kết thúc</th></tr></thead><tbody>
          <tr><td>Kế hoạch</td><td>{fmtDate(s.plannedStart)}</td><td>{fmtDate(s.plannedEnd)}</td></tr>
          <tr><td>Thực tế</td><td>{fmtDate(s.actualStart)}</td><td>{fmtDate(s.actualEnd)}</td></tr></tbody></table>
          <ProgressBar value={s.progress} planned={s.status === "Completed" ? undefined : s.plannedProgress} /></Card>
      </div>
      <Card title="Công việc liên quan" className="flush-card"><DataTable columns={taskColumns("compact")} rows={tasks} rowKey={(t) => t.id} pageSize={8} csvName={`tasks-${s.code}`} defaultSort={{ key: "plannedDue", dir: "asc" }} /></Card>
    </>
  );
}
