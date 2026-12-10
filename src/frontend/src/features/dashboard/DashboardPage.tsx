import { useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Bar, BarChart, CartesianGrid, Cell, Legend, Line, LineChart, Pie, PieChart, Tooltip, XAxis, YAxis } from "recharts";
import { useDomain } from "../../app/providers/AppProviders";
import { Badge, Card, ChartContainer, EmptyState, KpiCard, PageHeader, Tabs } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink, TaskLink } from "../../shared/components/links";
import { addDays, diffDays, fmtShort, weekStart } from "../../shared/utils/date";
import { TASK_STATUS, TASK_STATUS_ORDER } from "../../shared/utils/format";
import { dailySeries, sumBy, workloadRows } from "../../shared/utils/workload";
import { HIGH_UTILIZATION_PCT } from "../../shared/utils/domain";

export function DashboardPage() {
  const d = useDomain();
  const nav = useNavigate();
  const [trend, setTrend] = useState<"week" | "month">("week");
  const t = d.tasks;
  const overdue = t.filter((x) => x.dueState === "Overdue");
  const statusData = TASK_STATUS_ORDER.map((s) => ({ key: s, name: TASK_STATUS[s].label, value: t.filter((x) => x.status === s).length, color: TASK_STATUS[s].color }));

  const projectData = d.projects.map((p) => ({ id: p.id, name: p.code.replace("DEMO-PRJ-", "P"), "Thực tế": p.progress, "Kỳ vọng": p.plannedProgress }));
  const from = addDays(d.today, -29);
  const rows = useMemo(() => workloadRows(d, { from, to: d.today }), [d, from]);
  const byEmp = [...sumBy(rows, (r) => r.employeeId).entries()].map(([id, v]) => ({ id, name: d.employeeById.get(id)?.name.split(" ").slice(-2).join(" ") ?? id, "Planned (giờ)": Math.round(v.planned) })).sort((a, b) => b["Planned (giờ)"] - a["Planned (giờ)"]);
  const byTeam = [...sumBy(rows, (r) => r.teamId).entries()].map(([id, v]) => ({ id, name: d.teamName(id).replace("Nhóm ", ""), "Planned (giờ)": Math.round(v.planned) }));

  const trendData = useMemo(() => {
    const done = t.filter((x) => x.actualEnd);
    if (trend === "week") {
      const cur = weekStart(d.today);
      return Array.from({ length: 12 }, (_, i) => { const s = addDays(cur, -7 * (11 - i)); const e = addDays(s, 6); return { label: fmtShort(s), "Hoàn thành": done.filter((x) => x.actualEnd! >= s && x.actualEnd! <= e).length }; });
    }
    return Array.from({ length: 6 }, (_, i) => {
      const y = +d.today.slice(0, 4), m = +d.today.slice(5, 7) - 1 - (5 - i);
      const k = new Date(Date.UTC(y, m, 1)).toISOString().slice(0, 7);
      return { label: `${k.slice(5)}/${k.slice(0, 4)}`, "Hoàn thành": done.filter((x) => x.actualEnd!.startsWith(k)).length };
    });
  }, [t, trend, d.today]);
  void dailySeries; void Line; void LineChart;

  const severe = overdue.filter((x) => x.daysOverdue > 7).sort((a, b) => b.daysOverdue - a.daysOverdue).slice(0, 5);
  const soon = t.filter((x) => x.dueState !== "Completed" && x.dueState !== "Overdue" && diffDays(x.plannedDue, d.today) <= 3).slice(0, 5);
  const slow = d.projects.filter((p) => p.atRisk).slice(0, 5);
  const heavy = d.employees.filter((e) => e.highWorkload).sort((a, b) => b.utilization - a.utilization).slice(0, 5);
  const goPie = (e: unknown) => { const k = (e as { key?: string; payload?: { key?: string } })?.key ?? (e as { payload?: { key?: string } })?.payload?.key; if (k) nav(`/tasks?tab=${k}`); };

  return (
    <>
      <PageHeader title="Dashboard" description={`Tổng quan phòng triển khai · SAMPLE DATA · cập nhật theo ngày ${d.today.split("-").reverse().join("/")} (Asia/Ho_Chi_Minh)`} />
      <div className="kpi-row k7">
        <KpiCard label="Tổng nhân sự" value={d.employees.length} to="/employees" />
        <KpiCard label="Dự án đang triển khai" value={d.projects.filter((p) => p.status === "InProgress").length} tone="blue" to="/projects?status=InProgress" />
        <KpiCard label="Giải pháp đang thực hiện" value={d.solutions.filter((s) => s.status === "InProgress").length} tone="blue" to="/solutions?status=InProgress" />
        <KpiCard label="Tổng công việc" value={t.length} to="/tasks" />
        <KpiCard label="Đang thực hiện" value={t.filter((x) => x.status === "InProgress").length} tone="blue" to="/tasks?tab=InProgress" />
        <KpiCard label="Hoàn thành" value={t.filter((x) => x.status === "Completed").length} tone="green" to="/tasks?tab=Completed" />
        <KpiCard label="Quá hạn" value={overdue.length} tone="red" to="/overdue" />
      </div>

      <div className="grid-3">
        <ChartContainer title="Work Status Distribution" subtitle="Bấm vào một phần để mở danh sách" height={270}>
          <PieChart><Pie isAnimationActive={false} data={statusData} dataKey="value" nameKey="name" innerRadius={55} outerRadius={90} paddingAngle={2} onClick={goPie} cursor="pointer" label={(p: { value?: number }) => (p.value ? String(p.value) : "")}>
            {statusData.map((s) => <Cell key={s.key} fill={s.color} />)}</Pie><Tooltip /><Legend /></PieChart>
        </ChartContainer>
        <ChartContainer title="Project Progress" subtitle="Thực tế so với kỳ vọng tuyến tính (demo) · bấm cột để mở dự án" height={270}>
          <BarChart data={projectData}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={10} interval={0} /><YAxis fontSize={11} unit="%" domain={[0, 100]} /><Tooltip /><Legend />
            <Bar isAnimationActive={false} dataKey="Kỳ vọng" fill="#cbd5e1" radius={[3, 3, 0, 0]} onClick={(e) => nav(`/projects/${(e as unknown as { id: string }).id}`)} cursor="pointer" />
            <Bar isAnimationActive={false} dataKey="Thực tế" fill="#0d7c66" radius={[3, 3, 0, 0]} onClick={(e) => nav(`/projects/${(e as unknown as { id: string }).id}`)} cursor="pointer" /></BarChart>
        </ChartContainer>
        <ChartContainer title="Completion Trend" subtitle="Số công việc hoàn thành (theo ngày kết thúc thực tế)" height={270}
          actions={<Tabs tabs={[{ id: "week", label: "Tuần" }, { id: "month", label: "Tháng" }]} value={trend} onChange={setTrend} />}>
          <BarChart data={trendData}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="label" fontSize={11} /><YAxis allowDecimals={false} fontSize={11} /><Tooltip /><Bar isAnimationActive={false} dataKey="Hoàn thành" fill="#1f9d6b" radius={[3, 3, 0, 0]} /></BarChart>
        </ChartContainer>
      </div>

      <div className="grid-2 wide-left">
        <ChartContainer title="Workload by Employee" subtitle="Planned workload 30 ngày gần nhất (giờ) – không phải thước đo hiệu suất · bấm cột để mở nhân sự" height={300}>
          <BarChart data={byEmp}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={10} interval={0} angle={-35} textAnchor="end" height={70} /><YAxis fontSize={11} /><Tooltip />
            <Bar isAnimationActive={false} dataKey="Planned (giờ)" fill="#2f6fdb" radius={[3, 3, 0, 0]} cursor="pointer" onClick={(e) => nav(`/employees/${(e as unknown as { id: string }).id}`)} /></BarChart>
        </ChartContainer>
        <ChartContainer title="Workload by Team" subtitle="Planned workload 30 ngày (giờ)" height={300}>
          <BarChart data={byTeam} layout="vertical"><CartesianGrid strokeDasharray="3 3" horizontal={false} /><XAxis type="number" fontSize={11} /><YAxis type="category" dataKey="name" fontSize={11} width={120} /><Tooltip />
            <Bar isAnimationActive={false} dataKey="Planned (giờ)" fill="#8b5cf6" radius={[0, 3, 3, 0]} cursor="pointer" onClick={(e) => nav(`/tasks?team=${(e as unknown as { id: string }).id}`)} /></BarChart>
        </ChartContainer>
      </div>

      <div className="grid-4">
        <Card title="Quá hạn nghiêm trọng" subtitle="Trên 7 ngày" actions={<Link className="more" to="/overdue?bucket=%3E7">Xem tất cả</Link>}>
          {severe.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain">{severe.map((x) => <li key={x.id}><div><TaskLink id={x.id}>{x.code}</TaskLink><div className="sub">{x.assigneeName}</div></div><Badge tone="red">{x.daysOverdue} ngày</Badge></li>)}</ul>}
        </Card>
        <Card title="Sắp đến hạn" subtitle="Trong 3 ngày" actions={<Link className="more" to="/tasks?due=DueToday">Xem</Link>}>
          {soon.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain">{soon.map((x) => <li key={x.id}><div><TaskLink id={x.id}>{x.code}</TaskLink><div className="sub">{x.assigneeName}</div></div><Badge tone="amber">{diffDays(x.plannedDue, d.today) === 0 ? "Hôm nay" : `${diffDays(x.plannedDue, d.today)} ngày`}</Badge></li>)}</ul>}
        </Card>
        <Card title="Dự án tiến độ chậm" subtitle="Quy tắc demo" actions={<Link className="more" to="/projects?risk=1">Xem</Link>}>
          {slow.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain">{slow.map((p) => <li key={p.id}><div><ProjectLink id={p.id}>{p.code}</ProjectLink><div className="sub">{p.name}</div></div><Badge tone="red">{p.progress}% / {p.plannedProgress}%</Badge></li>)}</ul>}
        </Card>
        <Card title="Workload cao" subtitle={`≥ ${HIGH_UTILIZATION_PCT}% (ngưỡng demo)`} actions={<Link className="more" to="/employees?high=1">Xem</Link>}>
          {heavy.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain">{heavy.map((e) => <li key={e.id}><div><EmployeeLink id={e.id}>{e.name}</EmployeeLink><div className="sub">{e.teamName}</div></div><Badge tone="red">{e.utilization}%</Badge></li>)}</ul>}
        </Card>
      </div>
    </>
  );
}
