import { useNavigate } from "react-router-dom";
import { Bar, BarChart, CartesianGrid, Cell, Legend, Pie, PieChart, ReferenceLine, Tooltip, XAxis, YAxis } from "recharts";
import { Card, ChartContainer, EmptyState, ErrorState, KpiCard, LoadingState } from "../../shared/components/ui";
import { sysApi, sysDate, useAsync, type EmployeeTimeline, type SummaryBucket, type TimelineItem } from "./sysApi";
import { ITEM_STATES, ITEM_STATE_ORDER, PROJECT_STATES, PROJECT_STATE_ORDER } from "./SysStatus";

const PALETTE = ["#0d7c66", "#2f6fdb", "#e0a030", "#8b5cf6", "#c8443f", "#1f9d6b", "#0ea5b7", "#d9488f", "#64748b"];
const MUTED = "#cbd5e1";
/** "2026-06" -> "06/26" (compact so 20+ months stay readable). */
const monthLabel = (k: string) => (/^\d{4}-\d{2}$/.test(k) ? `${k.slice(5)}/${k.slice(2, 4)}` : k);
const colorOf = (i: number, key: string) => (key === "(trống)" ? MUTED : PALETTE[i % PALETTE.length]);

const NOTE = "Giá trị thô từ SYS; ý nghĩa chưa được xác minh nên không gán nhãn.";

/** Count by a raw SYS code. Clicking a bar/slice opens the matching list filtered by that exact raw value. */
export function CodeBars({ title, subtitle, data, to, name = "Số lượng", months = false }: { title: string; subtitle?: string; data: SummaryBucket[]; to?: (key: string) => string; name?: string; months?: boolean }) {
  const nav = useNavigate();
  if (data.length === 0) return <Card title={title} subtitle={subtitle ?? NOTE}><EmptyState title="Chưa có dữ liệu" /></Card>;
  return (
    <ChartContainer title={title} subtitle={subtitle ?? NOTE} height={260}>
      <BarChart data={data} margin={{ top: 8, right: 8, left: -8, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" vertical={false} />
        <XAxis dataKey="key" fontSize={11} interval={0} {...(months ? { angle: -50, textAnchor: "end", height: 52, tickFormatter: monthLabel } : {})} />
        <YAxis allowDecimals={false} fontSize={11} />
        <Tooltip />
        <Bar isAnimationActive={false} dataKey="count" name={name} radius={[3, 3, 0, 0]}
          cursor={to ? "pointer" : undefined}
          onClick={(_: unknown, i: number) => { const k = data[i]?.key; if (to && k && k !== "(trống)") nav(to(k)); }}>
          {data.map((d, i) => <Cell key={d.key} fill={colorOf(i, d.key)} />)}
        </Bar>
      </BarChart>
    </ChartContainer>
  );
}

export function CodeDonut({ title, data, to, subtitle }: { title: string; data: SummaryBucket[]; to?: (key: string) => string; subtitle?: string }) {
  const nav = useNavigate();
  if (data.length === 0) return <Card title={title} subtitle={subtitle ?? NOTE}><EmptyState title="Chưa có dữ liệu" /></Card>;
  return (
    <ChartContainer title={title} subtitle={subtitle ?? NOTE + " Bấm vào một phần để xem danh sách."} height={260}>
      <PieChart>
        <Pie isAnimationActive={false} data={data} dataKey="count" nameKey="key" innerRadius={55} outerRadius={90} paddingAngle={2}
          cursor={to ? "pointer" : undefined}
          onClick={(_: unknown, i: number) => { const k = data[i]?.key; if (to && k && k !== "(trống)") nav(to(k)); }}
          label={(p) => `${p.name}: ${p.value}`}>
          {data.map((d, i) => <Cell key={d.key} fill={colorOf(i, d.key)} />)}
        </Pie>
        <Tooltip /><Legend />
      </PieChart>
    </ChartContainer>
  );
}

export type StateMeta = Record<string, { label: string; color: string }>;

/** Derived late / done / not-done donut. Colours are fixed by meaning (red = overdue, green = done). */
export function StateDonut({ title, subtitle, data, meta, order, to }: { title: string; subtitle: string; data: SummaryBucket[]; meta: StateMeta; order: string[]; to?: (key: string) => string }) {
  const nav = useNavigate();
  const rows = order.map((k) => ({ key: k, label: meta[k]?.label ?? k, count: data.find((d) => d.key === k)?.count ?? 0, color: meta[k]?.color ?? MUTED })).filter((r) => r.count > 0);
  if (rows.length === 0) return <Card title={title} subtitle={subtitle}><EmptyState title="Chưa có dữ liệu" /></Card>;
  return (
    <ChartContainer title={title} subtitle={subtitle} height={290}>
      <PieChart>
        <Pie isAnimationActive={false} data={rows} dataKey="count" nameKey="label" innerRadius={55} outerRadius={92} paddingAngle={2} cursor={to ? "pointer" : undefined}
          onClick={(_: unknown, i: number) => { const k = rows[i]?.key; if (k && to) nav(to(k)); }}
          label={(p) => `${p.value}`}>
          {rows.map((r) => <Cell key={r.key} fill={r.color} />)}
        </Pie>
        <Tooltip /><Legend />
      </PieChart>
    </ChartContainer>
  );
}

const DAY = 86_400_000;
const dayOf = (s: string | null) => {
  const m = s ? /^(\d{4})-(\d{2})-(\d{2})/.exec(s) : null;
  return m ? Date.UTC(+m[1], +m[2] - 1, +m[3]) / DAY : null;
};
const fmtDay = (d: number) => { const x = new Date(d * DAY); return `${String(x.getUTCMonth() + 1).padStart(2, "0")}/${x.getUTCFullYear()}`; };
const todayVn = () => new Date().toLocaleDateString("en-CA", { timeZone: "Asia/Ho_Chi_Minh" });

/** Planned span of every project (DateFrom → DateTo) with a "today" marker. Purely the dates SYS returned. */
function ProjectTimeline({ items }: { items: TimelineItem[] }) {
  const rows = items.flatMap((p) => {
    const a = dayOf(p.dateFrom), b = dayOf(p.dateTo);
    return a !== null && b !== null && b >= a ? [{ ...p, a, b }] : [];
  });
  if (rows.length === 0) return <Card title="Lịch dự án (DateFrom → DateTo)"><EmptyState title="Chưa có dự án nào có đủ DateFrom và DateTo" /></Card>;
  const min = Math.min(...rows.map((r) => r.a)), max = Math.max(...rows.map((r) => r.b));
  const data = rows.map((r) => ({ code: r.code ?? r.id, name: r.name, from: r.dateFrom, to: r.dateTo, offset: r.a - min, span: Math.max(1, r.b - r.a), state: r.state }));
  const today = dayOf(todayVn())! - min;
  return (
    <ChartContainer title="Lịch dự án (DateFrom → DateTo)" subtitle={`${rows.length} dự án có đủ hai mốc ngày · đường đứt nét = hôm nay (giờ VN) · màu theo tình trạng kế hoạch (xanh lá: hoàn thành · đỏ: có việc quá hạn · xanh dương: đang thực hiện · xám: chưa bắt đầu/chưa có kế hoạch)`} height={Math.max(280, rows.length * 22 + 70)}>
      <BarChart data={data} layout="vertical" margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" horizontal={false} />
        <XAxis type="number" domain={[0, max - min]} fontSize={11} tickFormatter={(v: number) => fmtDay(min + v)} tickCount={8} />
        <YAxis type="category" dataKey="code" width={86} fontSize={10} interval={0} />
        <Tooltip content={({ payload }) => {
          const d = payload?.[0]?.payload as (typeof data)[number] | undefined;
          return d ? <div className="chart-tip"><b>{d.code}</b><div>{d.name}</div><div>{sysDate(d.from)} → {sysDate(d.to)}</div><div>{PROJECT_STATES[d.state]?.label ?? d.state}</div></div> : null;
        }} />
        <Bar isAnimationActive={false} dataKey="offset" stackId="t" fill="transparent" />
        <Bar isAnimationActive={false} dataKey="span" stackId="t" fill="#0d7c66" radius={[3, 3, 3, 3]}>{data.map((d, i) => <Cell key={i} fill={PROJECT_STATES[d.state]?.color ?? "#0d7c66"} />)}</Bar>
        {today >= 0 && today <= max - min && <ReferenceLine x={today} stroke="#c8443f" strokeDasharray="4 3" />}
      </BarChart>
    </ChartContainer>
  );
}

const KIND: Record<string, { label: string; color: string; path: string }> = {
  project: { label: "Dự án", color: "#0d7c66", path: "/projects/" },
  solution: { label: "Giải pháp", color: "#2f6fdb", path: "/solutions/" },
  requirement: { label: "Yêu cầu khách hàng", color: "#e0a030", path: "/requirements/" },
};

/** One person's projects, solutions and requirements on one time axis, so overlaps are visible. Dates come from the backend. */
export function EmployeeTimelineChart({ timeline }: { timeline: EmployeeTimeline | null | undefined }) {
  const nav = useNavigate();
  const t = timeline;
  if (!t || !Array.isArray(t.entries)) return null;
  const peakWeek = t.peakWeek ? sysDate(t.peakWeek) : null;
  const kpis = (
    <div className="kpi-row">
      <KpiCard label="Đang diễn ra hôm nay" value={t.activeToday} hint={"dự án / giải pháp / yêu cầu · " + sysDate(t.today)} />
      <KpiCard label="Nhiều nhất cùng lúc" value={t.peakConcurrent} hint={peakWeek ? "tuần bắt đầu " + peakWeek : undefined} />
      <KpiCard label="Trên lịch" value={t.entries.length} />
      <KpiCard label="Chưa đủ ngày (không vẽ)" value={t.withoutDates} />
    </div>
  );
  const rows = t.entries.flatMap((e) => {
    const a = dayOf(e.from), b = dayOf(e.to);
    return a !== null && b !== null && b >= a ? [{ ...e, a, b }] : [];
  });
  if (rows.length === 0) return <>{kpis}<Card title="Lịch công việc của nhân sự"><EmptyState title="Chưa có mục nào có đủ ngày bắt đầu và ngày kết thúc" /></Card></>;
  const min = Math.min(...rows.map((r) => r.a)), max = Math.max(...rows.map((r) => r.b));
  const data = rows.map((r, i) => ({ ...r, label: (r.code ?? r.id) + (r.requirementCode ? " · " + r.requirementCode : "") + "\u200b".repeat(i), offset: r.a - min, span: Math.max(1, r.b - r.a) }));
  const today = dayOf(t.today)! - min;
  return (
    <>
      {kpis}
      <ChartContainer title="Lịch công việc của nhân sự" subtitle={"Dự án, giải pháp (gộp cả yêu cầu tương ứng) và yêu cầu chưa có giải pháp · đường đứt nét = hôm nay · bấm một thanh để mở"} height={Math.max(220, rows.length * 24 + 80)}>
        <BarChart data={data} layout="vertical" margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
          <CartesianGrid strokeDasharray="3 3" horizontal={false} />
          <XAxis type="number" domain={[0, Math.max(1, max - min)]} fontSize={11} tickFormatter={(v: number) => fmtDay(min + v)} tickCount={8} />
          <YAxis type="category" dataKey="label" width={210} fontSize={10} interval={0} />
          <Tooltip content={({ payload }) => {
            const x = payload?.[0]?.payload as (typeof data)[number] | undefined;
            return x ? <div className="chart-tip"><b>{KIND[x.kind]?.label} {x.code}</b><div>{x.name}</div>{x.requirementCode && <div>Yêu cầu: {x.requirementCode}</div>}<div>{sysDate(x.from)} → {sysDate(x.to)}</div><div className="muted">{x.basis}</div>{x.role && <div>{x.role}</div>}</div> : null;
          }} />
          <Bar isAnimationActive={false} dataKey="offset" stackId="t" fill="transparent" legendType="none" />
          <Bar isAnimationActive={false} dataKey="span" stackId="t" radius={[3, 3, 3, 3]} cursor="pointer" legendType="none"
            onClick={(x: { payload?: { kind: string; id: string } }) => { const p = x?.payload; if (p && KIND[p.kind]) nav(KIND[p.kind].path + encodeURIComponent(p.id)); }}>
            {data.map((x, i) => <Cell key={i} fill={KIND[x.kind]?.color ?? "#64748b"} />)}
          </Bar>
          {today >= 0 && today <= max - min && <ReferenceLine x={today} stroke="#c8443f" strokeDasharray="4 3" />}
        </BarChart>
      </ChartContainer>
      <div className="tl-legend">{Object.values(KIND).map((k) => <span key={k.label}><i style={{ background: k.color }} />{k.label}</span>)}</div>
    </>
  );
}

export function SummaryCharts() {
  const res = useAsync(sysApi.summary, []);
  if (res.loading) return <LoadingState label="Đang tính số liệu từ dữ liệu SYS đã đồng bộ…" />;
  if (res.error) return <ErrorState message={res.error.message} onRetry={res.reload} />;
  const s = res.data!;
  if (!Array.isArray(s.projectsByState) || !Array.isArray(s.projectsByStatus) || !Array.isArray(s.projectTimeline))
    return <ErrorState message="Phản hồi /api/sys/summary không đúng định dạng mong đợi." onRetry={res.reload} />;
  return (
    <>
      <div className="kpi-row">
        <KpiCard label="Dự án" value={s.projects} to="/projects" />
        <KpiCard label="Giải pháp" value={s.solutions} to="/solutions" />
        <KpiCard label="Yêu cầu khách hàng" value={s.requirements} to="/requirements" />
        <KpiCard label="Mục kế hoạch dự án" value={s.planItems} hint="từ GetListPlanByProjectId" />
      </div>
      <h2 className="section-title">Tình trạng: trễ / đã xong / chưa xong</h2>
      <div className="grid-3">
        <StateDonut title="Dự án (theo kế hoạch)" subtitle="Bấm một phần để xem danh sách" data={s.projectsByState} meta={PROJECT_STATES} order={PROJECT_STATE_ORDER} to={(k) => "/projects?state=" + k} />
        <StateDonut title="Giải pháp" subtitle="Theo PlanDueDate / ActualDueDate" data={s.solutionsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={(k) => "/solutions?state=" + k} />
        <StateDonut title="Mục kế hoạch" subtitle="Theo PlanDueDate / DoneRatio" data={s.planItemsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={(k) => "/tasks?state=" + k} />
      </div>

      <h2 className="section-title">Dự án</h2>
      <div className="grid-2">
        <CodeDonut title="Dự án theo Status" data={s.projectsByStatus} to={(k) => "/projects?status=" + encodeURIComponent(k)} />
        <CodeBars title="Dự án theo StatusReality" data={s.projectsByStatusReality} />
      </div>
      <div className="grid-2">
        <CodeBars title="Dự án theo mức Priority" data={s.projectsByPriority} />
        <CodeBars title="Dự án theo tháng DateTo" subtitle="Số dự án có DateTo rơi vào từng tháng (theo ngày SYS trả về)" data={s.projectsByDateToMonth} name="Số dự án" months />
      </div>
      <ProjectTimeline items={s.projectTimeline} />

      <h2 className="section-title">Kế hoạch dự án</h2>
      <div className="grid-2">
        <CodeBars title="Mục kế hoạch theo DoneRatio" subtitle="Nhóm theo khoảng giá trị DoneRatio thô (0 · 1–49 · 50–99 · 100); không phải đánh giá hiệu suất" data={s.planItemsByDoneRatio} />
        <CodeBars title="Mục kế hoạch theo Status" data={s.planItemsByStatus} />
      </div>

      <h2 className="section-title">Giải pháp &amp; yêu cầu khách hàng</h2>
      <div className="grid-2">
        <CodeBars title="Giải pháp theo Status" data={s.solutionsByStatus} to={(k) => "/solutions?status=" + encodeURIComponent(k)} />
        <CodeBars title="Giải pháp theo tháng PlanDueDate" subtitle="Theo ngày SYS trả về" data={s.solutionsByPlanDueMonth} name="Số giải pháp" months />
      </div>
      <div className="grid-2">
        <CodeBars title="Yêu cầu khách hàng theo Status" data={s.requirementsByStatus} to={(k) => "/requirements?status=" + encodeURIComponent(k)} />
        <CodeBars title="Yêu cầu theo tháng NgayKHCanBG" subtitle="Theo ngày SYS trả về" data={s.requirementsByNgayKHCanBGMonth} name="Số yêu cầu" months />
      </div>
    </>
  );
}
