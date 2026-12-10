import { Link, useParams } from "react-router-dom";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { Badge, Card, EmptyState, KpiCard, PageHeader, ProgressBar, StatusBadge } from "../../shared/components/ui";
import { EmployeeLink, SolutionLink } from "../../shared/components/links";
import { taskColumns } from "../tasks/taskColumns";
import { diffDays, fmtDate } from "../../shared/utils/date";
import { Timeline } from "../../shared/components/Timeline";
import type { SolutionView } from "../../shared/types";

export function ProjectDetailPage() {
  const d = useDomain();
  const { id = "" } = useParams();
  const p = d.projects.find((x) => x.id === id);
  if (!p) return <><PageHeader title="Không tìm thấy dự án" /><EmptyState title="Dự án không tồn tại hoặc nằm ngoài phạm vi vai trò hiện tại" /><Link className="btn" to="/projects">Về danh sách dự án</Link></>;
  const tasks = d.tasks.filter((t) => t.projectId === p.id);
  const sols = d.solutions.filter((s) => s.projectId === p.id);
  const overdue = tasks.filter((t) => t.dueState === "Overdue");
  const members = p.memberIds.map((m) => d.employeeById.get(m)!).filter(Boolean);
  const solCols: Column<SolutionView>[] = [
    { key: "code", header: "Mã", sort: (s) => s.code, render: (s) => <SolutionLink id={s.id}>{s.code}</SolutionLink> },
    { key: "name", header: "Giải pháp", sort: (s) => s.name, render: (s) => s.name },
    { key: "owner", header: "Owner", sort: (s) => s.ownerName, render: (s) => <EmployeeLink id={s.ownerId}>{s.ownerName}</EmployeeLink> },
    { key: "due", header: "Hạn KH", sort: (s) => s.plannedEnd, csv: (s) => s.plannedEnd, render: (s) => fmtDate(s.plannedEnd) },
    { key: "prog", header: "Tiến độ", sort: (s) => s.progress, render: (s) => <ProgressBar value={s.progress} />, width: "140px" },
    { key: "st", header: "Trạng thái", sort: (s) => s.status, render: (s) => <StatusBadge kind="project" value={s.status} /> },
  ];
  const gap = p.progress - p.plannedProgress;
  const scoped = d.employees.length < d.dataset.employees.length;
  return (
    <>
      <PageHeader title={p.name} description={`${p.code} · ${p.customer} · SAMPLE DATA`} actions={<Link className="btn" to="/projects">← Danh sách</Link>} />
      <div className="chips"><StatusBadge kind="project" value={p.status} />{p.atRisk && <Badge tone="red">Nguy cơ chậm tiến độ</Badge>}{p.overdueCount > 0 && <Badge tone="amber">{p.overdueCount} CV quá hạn</Badge>}</div>
      {scoped && <p className="notice">Danh sách công việc/giải pháp bên dưới chỉ gồm phần thuộc phạm vi vai trò demo hiện tại; số liệu tổng quan tính trên toàn dự án.</p>}
      <div className="kpi-row">
        <KpiCard label="Tiến độ thực tế" value={`${p.progress}%`} hint={`Kỳ vọng tuyến tính ${p.plannedProgress}%`} />
        <KpiCard label="Chênh lệch vs kỳ vọng" value={`${gap > 0 ? "+" : ""}${gap} đ.%`} tone={gap <= -15 ? "red" : gap < 0 ? "amber" : "green"} />
        <KpiCard label="Công việc" value={`${p.completedCount}/${p.taskCount}`} hint="hoàn thành / tổng" />
        <KpiCard label="Quá hạn" value={p.overdueCount} tone={p.overdueCount ? "red" : undefined} />
        <KpiCard label="Giải pháp" value={p.solutionCount} />
      </div>
      <div className="grid-2">
        <Card title="Project Progress"><ProgressBar value={p.progress} planned={p.status === "Completed" ? undefined : p.plannedProgress} tone={p.atRisk ? "red" : "teal"} />
          <p className="muted">Vạch đứng = kỳ vọng tuyến tính theo thời gian (quy tắc demo, chưa phải baseline được phê duyệt).</p></Card>
        <Card title="Project Information">
          <dl className="dl"><dt>Khách hàng</dt><dd>{p.customer}</dd><dt>Project Manager</dt><dd><EmployeeLink id={p.managerId}>{p.managerName}</EmployeeLink></dd>
            <dt>Nhóm</dt><dd>{p.teamName}</dd><dt>Kế hoạch</dt><dd>{fmtDate(p.plannedStart)} → {fmtDate(p.plannedEnd)}</dd>
            <dt>Thực tế</dt><dd>{fmtDate(p.actualStart)} → {fmtDate(p.actualEnd)}</dd>
            <dt>Còn lại</dt><dd>{p.status === "Completed" ? "Đã hoàn thành" : `${diffDays(p.plannedEnd, d.today)} ngày đến hạn kế hoạch`}</dd></dl>
        </Card>
      </div>
      <Card title="Timeline giải pháp" subtitle="Thanh = từ hạn bắt đầu đến hạn kế hoạch; đường dọc = hôm nay"><Timeline today={d.today} items={sols.map((s) => ({ id: s.id, label: s.code, from: s.plannedStart, to: s.plannedEnd, progress: s.progress, risk: s.atRisk, to_: `/solutions/${s.id}` }))} /></Card>
      <Card title="Solutions" className="flush-card"><DataTable columns={solCols} rows={sols} rowKey={(s) => s.id} pageSize={5} /></Card>
      <div className="grid-2">
        <Card title="Team Members"><ul className="plain">{members.map((m) => <li key={m.id}><EmployeeLink id={m.id}>{m.name}</EmployeeLink><span className="muted">{m.position} · {m.teamName}</span></li>)}</ul></Card>
        <Card title="Công việc quá hạn" className="flush-card"><DataTable columns={taskColumns("compact").slice(0, 5)} rows={overdue} rowKey={(t) => t.id} pageSize={5} emptyHint="Không có công việc quá hạn." /></Card>
      </div>
      <Card title="Tasks" className="flush-card"><DataTable columns={taskColumns("compact")} rows={tasks} rowKey={(t) => t.id} pageSize={8} csvName={`tasks-${p.code}`} defaultSort={{ key: "plannedDue", dir: "asc" }} /></Card>
    </>
  );
}
