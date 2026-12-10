import { useMemo } from "react";
import { Link } from "react-router-dom";
import { Bar, BarChart, CartesianGrid, ComposedChart, Legend, Line, Tooltip, XAxis, YAxis } from "recharts";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { FilterBar, Select, useUrlFilters } from "../../shared/components/filters";
import { Badge, Card, ChartContainer, KpiCard, PageHeader } from "../../shared/components/ui";
import { addDays, fmtDate, fmtShort, monthEnd, monthStart, prevMonthStart, quarterEnd, quarterStart } from "../../shared/utils/date";
import { capacityHours, dailySeries, HIGH_UTILIZATION_PCT, sumBy, workloadRows } from "../../shared/utils/workload";

const KEYS = ["period", "team", "employee", "project"] as const;
const PERIODS = [
  { value: "30d", label: "30 ngày gần nhất" }, { value: "month", label: "Tháng này" },
  { value: "lastmonth", label: "Tháng trước" }, { value: "quarter", label: "Quý này" },
];

interface EmpRow { id: string; name: string; team: string; planned: number; actual: number; util: number }

export function WorkloadPage() {
  const d = useDomain();
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const period = v.period || "30d";
  const [from, to] = useMemo(() => {
    if (period === "month") return [monthStart(d.today), monthEnd(d.today)];
    if (period === "lastmonth") { const s = prevMonthStart(d.today); return [s, monthEnd(s)]; }
    if (period === "quarter") return [quarterStart(d.today), quarterEnd(d.today)];
    return [addDays(d.today, -29), d.today];
  }, [period, d.today]);
  const rows = useMemo(() => workloadRows(d, { from, to, teamId: v.team || undefined, employeeId: v.employee || undefined, projectId: v.project || undefined }), [d, from, to, v.team, v.employee, v.project]);
  const cap = capacityHours(from, to);

  const emps: EmpRow[] = [...sumBy(rows, (r) => r.employeeId).entries()].map(([id, s]) => ({
    id, name: d.employeeById.get(id)?.name ?? id, team: d.employeeById.get(id)?.teamName ?? "", planned: Math.round(s.planned), actual: s.actual, util: Math.round((100 * s.planned) / cap),
  })).sort((a, b) => b.planned - a.planned);
  const teams = [...sumBy(rows, (r) => r.teamId).entries()].map(([id, s]) => ({ name: d.teamName(id).replace("Nhóm ", ""), Planned: Math.round(s.planned), "Work Diary": s.actual }));
  const projs = [...sumBy(rows, (r) => r.projectId).entries()].map(([id, s]) => ({ name: d.projectById.get(id)?.code.replace("DEMO-", "") ?? id, Planned: Math.round(s.planned), "Work Diary": s.actual })).sort((a, b) => b.Planned - a.Planned);
  const series = dailySeries(rows, from, to).map((s) => ({ ...s, label: fmtShort(s.date) }));
  const totalP = Math.round(emps.reduce((s, e) => s + e.planned, 0)), totalA = emps.reduce((s, e) => s + e.actual, 0);
  const high = emps.filter((e) => e.util >= HIGH_UTILIZATION_PCT);
  const buckets = [["<50%", 0, 50], ["50–70%", 50, 70], ["70–90%", 70, 90], ["90–110%", 90, 110], [">110%", 110, 1e9]] as const;
  const dist = buckets.map(([name, lo, hi]) => ({ name, "Số nhân sự": emps.filter((e) => e.util >= lo && e.util < hi).length }));

  const cols: Column<EmpRow>[] = [
    { key: "n", header: "Nhân sự", sort: (e) => e.name, render: (e) => <Link className="ent-link" to={`/employees/${e.id}`}>{e.name}</Link> },
    { key: "t", header: "Nhóm", sort: (e) => e.team, render: (e) => e.team },
    { key: "p", header: "Planned (giờ)", sort: (e) => e.planned, align: "right", render: (e) => e.planned },
    { key: "a", header: "Work Diary (giờ)", sort: (e) => e.actual, align: "right", render: (e) => e.actual },
    { key: "u", header: "Utilization (planned / capacity)", sort: (e) => e.util, csv: (e) => `${e.util}%`, align: "right", render: (e) => <Badge tone={e.util >= HIGH_UTILIZATION_PCT ? "red" : "teal"}>{e.util}%</Badge> },
  ];
  return (
    <>
      <PageHeader title="Workload" description={`Kỳ ${fmtDate(from)} – ${fmtDate(to)} · capacity ${cap} giờ/người (8h × ngày làm việc T2–T6; lịch nghỉ lễ TBD).`} />
      <p className="notice"><b>Planned</b> = giờ kế hoạch của công việc, phân bổ đều theo ngày làm việc. <b>Work Diary</b> = giờ khai báo trong nhật ký mẫu, <u>không</u> khẳng định là actual effort đầy đủ hoặc đã xác thực. Hai số liệu luôn tách riêng và không dùng để xếp hạng nhân viên.</p>
      <FilterBar onReset={reset} active={active}>
        <Select label="Kỳ (tháng / quý)" value={period === "30d" ? "" : period} allLabel="30 ngày gần nhất" onChange={(x) => set({ period: x })} options={PERIODS.slice(1)} />
        <Select label="Nhóm" value={v.team} onChange={(x) => set({ team: x })} options={[...new Map(d.employees.map((e) => [e.teamId, e.teamName])).entries()].map(([value, label]) => ({ value, label }))} />
        <Select label="Nhân sự" value={v.employee} onChange={(x) => set({ employee: x })} options={d.employees.map((e) => ({ value: e.id, label: e.name }))} />
        <Select label="Dự án" value={v.project} onChange={(x) => set({ project: x })} options={d.projects.map((p) => ({ value: p.id, label: p.code }))} />
      </FilterBar>
      <div className="kpi-row">
        <KpiCard label="Planned workload" value={`${totalP} giờ`} tone="blue" />
        <KpiCard label="Work Diary (khai báo)" value={`${totalA} giờ`} tone="amber" hint="chưa xác thực" />
        <KpiCard label="Nhân sự có workload" value={emps.length} />
        <KpiCard label="Workload cao" value={high.length} tone="red" hint={`≥ ${HIGH_UTILIZATION_PCT}% (ngưỡng demo)`} />
      </div>
      <div className="grid-2">
        <ChartContainer title="Workload Trend" subtitle="Giờ theo ngày: Planned vs Work Diary" height={280}>
          <ComposedChart data={series}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="label" fontSize={11} interval={Math.max(0, Math.floor(series.length / 10))} /><YAxis fontSize={11} /><Tooltip /><Legend />
            <Bar isAnimationActive={false} dataKey="planned" name="Planned" fill="#2f6fdb" radius={[2, 2, 0, 0]} /><Line isAnimationActive={false} type="monotone" dataKey="actual" name="Work Diary" stroke="#e0a030" dot={false} strokeWidth={2} /></ComposedChart>
        </ChartContainer>
        <ChartContainer title="Workload Distribution" subtitle="Số nhân sự theo mức utilization (planned/capacity)" height={280}>
          <BarChart data={dist}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={11} /><YAxis allowDecimals={false} fontSize={11} /><Tooltip /><Bar isAnimationActive={false} dataKey="Số nhân sự" fill="#8b5cf6" radius={[3, 3, 0, 0]} /></BarChart>
        </ChartContainer>
      </div>
      <ChartContainer title="Workload by Employee – Planned vs Work Diary" height={320}>
        <BarChart data={emps.map((e) => ({ name: e.name.split(" ").slice(-2).join(" "), Planned: e.planned, "Work Diary": e.actual }))}>
          <CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={10} interval={0} angle={-35} textAnchor="end" height={70} /><YAxis fontSize={11} /><Tooltip /><Legend />
          <Bar isAnimationActive={false} dataKey="Planned" fill="#2f6fdb" radius={[3, 3, 0, 0]} /><Bar isAnimationActive={false} dataKey="Work Diary" fill="#e0a030" radius={[3, 3, 0, 0]} /></BarChart>
      </ChartContainer>
      <div className="grid-2">
        <ChartContainer title="Workload by Team" height={260}><BarChart data={teams}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={10} interval={0} /><YAxis fontSize={11} /><Tooltip /><Legend /><Bar isAnimationActive={false} dataKey="Planned" fill="#2f6fdb" radius={[3, 3, 0, 0]} /><Bar isAnimationActive={false} dataKey="Work Diary" fill="#e0a030" radius={[3, 3, 0, 0]} /></BarChart></ChartContainer>
        <ChartContainer title="Workload by Project" height={260}><BarChart data={projs}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="name" fontSize={10} interval={0} /><YAxis fontSize={11} /><Tooltip /><Legend /><Bar isAnimationActive={false} dataKey="Planned" fill="#0d7c66" radius={[3, 3, 0, 0]} /><Bar isAnimationActive={false} dataKey="Work Diary" fill="#e0a030" radius={[3, 3, 0, 0]} /></BarChart></ChartContainer>
      </div>
      <Card title="High Workload Employees" subtitle={`Utilization ≥ ${HIGH_UTILIZATION_PCT}% trong kỳ – gợi ý cân đối phân công, không phải đánh giá cá nhân`} className="flush-card">
        <DataTable columns={cols} rows={high} rowKey={(e) => e.id} pageSize={8} csvName="high-workload-sample-data" defaultSort={{ key: "u", dir: "desc" }} emptyHint="Không có nhân sự vượt ngưỡng trong kỳ này." />
      </Card>
      <Card title="Tất cả nhân sự trong kỳ" className="flush-card"><DataTable columns={cols} rows={emps} rowKey={(e) => e.id} pageSize={10} csvName="workload-sample-data" defaultSort={{ key: "p", dir: "desc" }} /></Card>
    </>
  );
}
