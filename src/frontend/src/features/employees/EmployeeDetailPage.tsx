import { Link, useParams } from "react-router-dom";
import { Area, ComposedChart, CartesianGrid, Legend, Line, Tooltip, XAxis, YAxis } from "recharts";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable } from "../../shared/components/DataTable";
import { Card, ChartContainer, EmptyState, KpiCard, PageHeader, ProgressBar, StatusBadge } from "../../shared/components/ui";
import { ProjectLink } from "../../shared/components/links";
import { taskColumns } from "../tasks/taskColumns";
import { addDays, fmtShort } from "../../shared/utils/date";
import { dailySeries, workloadRows } from "../../shared/utils/workload";
import { HIGH_UTILIZATION_PCT } from "../../shared/utils/domain";
import { UtilBadge } from "./EmployeesPage";
import { initials } from "../../shared/utils/format";

export function EmployeeDetailPage() {
  const d = useDomain();
  const { id = "" } = useParams();
  const e = d.employees.find((x) => x.id === id);
  if (!e) return <><PageHeader title="Không tìm thấy nhân sự" /><EmptyState title="Nhân sự không tồn tại hoặc nằm ngoài phạm vi vai trò hiện tại" hint="Thử đổi vai trò demo hoặc quay lại danh sách." /><Link className="btn" to="/employees">Về danh sách nhân sự</Link></>;
  const tasks = d.tasks.filter((t) => t.assigneeId === e.id);
  const overdue = tasks.filter((t) => t.dueState === "Overdue");
  const projects = e.projectIds.map((pid) => d.projectById.get(pid)!).filter(Boolean);
  const from = addDays(d.today, -29);
  const series = dailySeries(workloadRows(d, { from, to: d.today, employeeId: e.id }), from, d.today).map((s) => ({ ...s, label: fmtShort(s.date) }));
  const lead = d.dataset.teams.find((t) => t.id === e.teamId)?.leadId;
  return (
    <>
      <PageHeader title={e.name} description={`${e.code} · ${e.position} · ${e.teamName}`} actions={<Link className="btn" to="/employees">← Danh sách</Link>} />
      <div className="profile card">
        <span className="avatar xl">{initials(e.name)}</span>
        <div><h3>{e.name}</h3><p>{e.position} · {e.teamName}</p><p className="muted">Trưởng nhóm: {d.employeeById.get(lead ?? "")?.name ?? "—"} · Dữ liệu mẫu, không phải hồ sơ nhân sự thật</p></div>
      </div>
      <div className="kpi-row">
        <KpiCard label="Tổng công việc" value={tasks.length} />
        <KpiCard label="Đang thực hiện" value={tasks.filter((t) => t.status === "InProgress").length} tone="blue" />
        <KpiCard label="Quá hạn" value={overdue.length} tone={overdue.length ? "red" : undefined} />
        <KpiCard label="Dự án tham gia" value={projects.length} />
        <KpiCard label="Utilization (30 ngày)" value={<UtilBadge e={e} />} hint={`${e.plannedHours30}/${e.capacity30} giờ · ngưỡng cao ${HIGH_UTILIZATION_PCT}%`} />
      </div>
      <p className="notice">Số lượng công việc hoặc số việc quá hạn không phản ánh hiệu suất. Chỉ dùng để nhận diện nơi cần hỗ trợ/phân bổ lại.</p>
      <div className="grid-2">
        <ChartContainer title="Workload 30 ngày" subtitle="Planned (từ kế hoạch task) tách riêng với Work Diary (giờ khai báo – chưa xác thực)" height={250}>
          <ComposedChart data={series}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="label" interval={4} fontSize={11} /><YAxis fontSize={11} unit="h" /><Tooltip /><Legend />
            <Area isAnimationActive={false} type="monotone" dataKey="planned" name="Planned (giờ)" stroke="#0d7c66" fill="#0d7c6633" />
            <Line isAnimationActive={false} type="monotone" dataKey="actual" name="Work Diary (giờ)" stroke="#e0a030" dot={false} />
          </ComposedChart>
        </ChartContainer>
        <Card title="Dự án tham gia">
          {projects.length === 0 ? <EmptyState /> : <ul className="plain">{projects.map((p) => (
            <li key={p.id}><div><ProjectLink id={p.id}>{p.code}</ProjectLink> <span className="muted">{p.name}</span></div><div className="row-r"><StatusBadge kind="project" value={p.status} /><ProgressBar value={p.progress} planned={p.plannedProgress} /></div></li>))}</ul>}
        </Card>
      </div>
      <Card title="Công việc quá hạn" className="flush-card">
        <DataTable columns={taskColumns("compact")} rows={overdue} rowKey={(t) => t.id} pageSize={5} emptyHint="Không có công việc quá hạn." />
      </Card>
      <Card title="Danh sách công việc" className="flush-card">
        <DataTable columns={taskColumns("compact")} rows={tasks} rowKey={(t) => t.id} pageSize={8} csvName={`tasks-${e.code}`} defaultSort={{ key: "plannedDue", dir: "asc" }} />
      </Card>
    </>
  );
}
