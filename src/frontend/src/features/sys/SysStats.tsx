import type { ReactNode } from "react";
import { Bar, BarChart, CartesianGrid, Cell, ReferenceLine, Tooltip, XAxis, YAxis } from "recharts";
import { Card, ChartContainer, EmptyState, ErrorState, KpiCard, LoadingState } from "../../shared/components/ui";
import { sysApi, sysDate, useAsync, type Async, type SourceStatus, type SummaryBucket, type SyncRun, type SysSummary } from "./sysApi";
import { CodeBars, CodeDonut, StateDonut } from "./SysCharts";
import { ITEM_STATES, ITEM_STATE_ORDER, PROJECT_STATES, PROJECT_STATE_ORDER } from "./SysStatus";

// Every screen opens with a statistics block (KPIs + charts). All numbers come from the backend summary endpoints or are counted
// from the rows the page already loaded; nothing is estimated. Counts describe groups of records, never an individual's performance.

const n = (b: SummaryBucket[] | undefined, k: string) => b?.find((x) => x.key === k)?.count ?? 0;
const countBy = (xs: (string | null | undefined)[]): SummaryBucket[] => {
  const m = new Map<string, number>();
  for (const x of xs) m.set(x || "(trống)", (m.get(x || "(trống)") ?? 0) + 1);
  return [...m].map(([key, count]) => ({ key, count }));
};

/** Loads one aggregate and renders it, with honest loading / error states. A malformed payload renders nothing rather than wrong numbers. */
function Gate<T>({ res, ok, children }: { res: Async<T>; ok: (d: T) => boolean; children: (d: T) => ReactNode }) {
  if (res.loading) return <LoadingState label="Đang tính số liệu tổng hợp…" />;
  if (res.error) return <ErrorState message={"Không tính được số liệu tổng hợp: " + res.error.message} onRetry={res.reload} />;
  if (!res.data || !ok(res.data)) return null;
  return <div className="stats-top">{children(res.data)}</div>;
}

const hasSummary = (s: SysSummary) => Array.isArray(s.projectsByState) && Array.isArray(s.solutionsByState) && Array.isArray(s.planItemsByState);

// ---------------- list pages ----------------
export function ProjectsStats() {
  const res = useAsync(sysApi.summary, []);
  return (
    <Gate res={res} ok={hasSummary}>{(s) => (<>
      <div className="kpi-row">
        <KpiCard label="Tổng số dự án" value={s.projects} />
        <KpiCard label="Có việc quá hạn" value={n(s.projectsByState, "HasOverdue")} tone="red" to="/projects?state=HasOverdue" />
        <KpiCard label="Đang thực hiện" value={n(s.projectsByState, "InProgress")} to="/projects?state=InProgress" />
        <KpiCard label="Hoàn thành kế hoạch" value={n(s.projectsByState, "Completed")} tone="green" to="/projects?state=Completed" />
      </div>
      <div className="grid-3">
        <StateDonut title="Tình trạng dự án" subtitle="Suy ra từ kế hoạch · bấm để lọc" data={s.projectsByState} meta={PROJECT_STATES} order={PROJECT_STATE_ORDER} to={(k) => "/projects?state=" + k} />
        <CodeDonut title="Dự án theo Status" data={s.projectsByStatus ?? []} to={(k) => "/projects?status=" + encodeURIComponent(k)} />
        <CodeBars title="Dự án theo tháng DateTo" subtitle="Số dự án có DateTo rơi vào từng tháng" data={s.projectsByDateToMonth ?? []} name="Số dự án" months />
      </div>
    </>)}</Gate>
  );
}

export function SolutionsStats() {
  const res = useAsync(sysApi.summary, []);
  return (
    <Gate res={res} ok={hasSummary}>{(s) => (<>
      <div className="kpi-row">
        <KpiCard label="Tổng số giải pháp" value={s.solutions} />
        <KpiCard label="Quá hạn" value={n(s.solutionsByState, "Overdue")} tone="red" to="/solutions?state=Overdue" />
        <KpiCard label="Hoàn thành" value={n(s.solutionsByState, "Completed")} tone="green" to="/solutions?state=Completed" />
        <KpiCard label="Chưa gắn dự án" value={n(s.solutionsByProjectLink, "Chưa gắn dự án")} hint={"đã gắn " + n(s.solutionsByProjectLink, "Đã gắn dự án")} />
      </div>
      <div className="grid-3">
        <StateDonut title="Tình trạng giải pháp" subtitle="Theo PlanDueDate / ActualDueDate · bấm để lọc" data={s.solutionsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={(k) => "/solutions?state=" + k} />
        <CodeBars title="Giải pháp theo Status" data={s.solutionsByStatus ?? []} to={(k) => "/solutions?status=" + encodeURIComponent(k)} />
        <CodeBars title="Giải pháp theo tháng PlanDueDate" data={s.solutionsByPlanDueMonth ?? []} name="Số giải pháp" months />
      </div>
    </>)}</Gate>
  );
}

export function RequirementsStats() {
  const res = useAsync(sysApi.summary, []);
  return (
    <Gate res={res} ok={(s) => Array.isArray(s.requirementsByStatus)}>{(s) => (<>
      <div className="kpi-row">
        <KpiCard label="Tổng số yêu cầu" value={s.requirements} />
        <KpiCard label="Chưa có giải pháp" value={n(s.requirementsBySolutionCount, "0")} tone="amber" />
        <KpiCard label="Có 1 giải pháp" value={n(s.requirementsBySolutionCount, "1")} />
        <KpiCard label="Có từ 2 giải pháp" value={n(s.requirementsBySolutionCount, "2") + n(s.requirementsBySolutionCount, "3 trở lên")} />
      </div>
      <div className="grid-3">
        <CodeBars title="Yêu cầu theo Status" data={s.requirementsByStatus} to={(k) => "/requirements?status=" + encodeURIComponent(k)} />
        <CodeBars title="Yêu cầu theo số giải pháp" subtitle="Số giải pháp SYS ghi trong từng yêu cầu" data={s.requirementsBySolutionCount ?? []} name="Số yêu cầu" />
        <CodeBars title="Yêu cầu theo tháng NgayKHCanBG" data={s.requirementsByNgayKHCanBGMonth ?? []} name="Số yêu cầu" months />
      </div>
    </>)}</Gate>
  );
}

export function TasksStats({ overdueOnly = false }: { overdueOnly?: boolean }) {
  const res = useAsync(sysApi.summary, []);
  const link = (k: string) => (overdueOnly ? "/overdue" : "/tasks?state=" + k);
  return (
    <Gate res={res} ok={hasSummary}>{(s) => (<>
      <div className="kpi-row">
        <KpiCard label="Tổng số mục kế hoạch" value={s.planItems} to="/tasks" />
        <KpiCard label="Quá hạn" value={n(s.planItemsByState, "Overdue")} tone="red" to="/overdue" />
        <KpiCard label="Hoàn thành" value={n(s.planItemsByState, "Completed")} tone="green" to="/tasks?state=Completed" />
        <KpiCard label="Còn hạn / đến hạn hôm nay" value={n(s.planItemsByState, "NotDue") + n(s.planItemsByState, "DueToday")} to="/tasks?state=NotDue" />
      </div>
      <div className="grid-3">
        <StateDonut title="Tình trạng mục kế hoạch" subtitle="Theo PlanDueDate / DoneRatio" data={s.planItemsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={link} />
        <CodeBars title="Mục kế hoạch theo DoneRatio" subtitle="Nhóm theo khoảng giá trị DoneRatio thô" data={s.planItemsByDoneRatio ?? []} />
        <CodeBars title="Mục quá hạn theo dự án" subtitle="12 dự án có nhiều mục quá hạn nhất (theo mã dự án)" data={s.planOverdueByProject ?? []} name="Mục quá hạn" months />
      </div>
    </>)}</Gate>
  );
}

export function EmployeesStats() {
  const res = useAsync(sysApi.peopleSummary, []);
  const SOURCES: Record<string, string> = { "project.ManageId": "Quản lý dự án", "solution.ReceiverId": "Nhận giải pháp", "requirement.Reciever": "Nhận yêu cầu" };
  return (
    <Gate res={res} ok={(p) => Array.isArray(p.bySource) && Array.isArray(p.rosterBySolutionCount)}>{(p) => (<>
      <div className="kpi-row">
        <KpiCard label="Nhân viên phòng" value={p.roster} />
        <KpiCard label="Có liên kết dự án/giải pháp/yêu cầu" value={p.rosterLinked} hint={"chưa liên kết: " + p.rosterUnlinked} />
        <KpiCard label="Có giải pháp quá hạn" value={p.rosterWithOverdueSolution} tone={p.rosterWithOverdueSolution > 0 ? "red" : undefined} />
        <KpiCard label="Người khác trong dữ liệu" value={p.other} hint="không thuộc danh sách phòng" />
      </div>
      <div className="grid-3">
        <CodeDonut title="Nhân viên phòng: có / chưa có liên kết" subtitle="Có ít nhất một dự án, giải pháp hoặc yêu cầu" data={[{ key: "Có liên kết", count: p.rosterLinked }, { key: "Chưa liên kết", count: p.rosterUnlinked }]} />
        <CodeBars title="Số người theo vai trò xuất hiện" subtitle="Một người có thể giữ nhiều vai trò" data={p.bySource.map((b) => ({ key: SOURCES[b.key] ?? b.key, count: b.count }))} name="Số người" />
        <CodeBars title="Nhân viên phòng theo số giải pháp nhận" subtitle="Phân bố của nhóm, không xếp hạng cá nhân" data={p.rosterBySolutionCount} name="Số nhân viên" />
      </div>
    </>)}</Gate>
  );
}

export function AssigneesStats() {
  const res = useAsync(sysApi.assigneeSummary, []);
  const STATE: Record<string, { label: string; color: string }> = {
    Completed: { label: "Hoàn thành", color: "#1f9d6b" }, Overdue: { label: "Quá hạn", color: "#c8443f" },
    Open: { label: "Đang mở (chưa quá hạn)", color: "#2f6fdb" }, Excluded: { label: "Không tính", color: "#cbd5e1" },
  };
  return (
    <Gate res={res} ok={(a) => Array.isArray(a.assignmentsByState) && Array.isArray(a.accountsByItemCount)}>{(a) => (<>
      <div className="kpi-row">
        <KpiCard label="Tài khoản được giao việc" value={a.accounts} />
        <KpiCard label="Lượt giao mục kế hoạch" value={a.assignments} hint="một mục có thể giao nhiều tài khoản" />
        <KpiCard label="Tài khoản có mục quá hạn" value={a.accountsWithOverdue} tone={a.accountsWithOverdue > 0 ? "red" : undefined} />
        <KpiCard label="Lượt giao quá hạn" value={n(a.assignmentsByState, "Overdue")} tone="red" />
      </div>
      <div className="grid-2">
        <StateDonut title="Lượt giao theo tình trạng" subtitle="Theo PlanDueDate / DoneRatio" data={a.assignmentsByState} meta={STATE as never} order={["Completed", "Overdue", "Open", "Excluded"]} />
        <CodeBars title="Tài khoản theo số mục được giao" subtitle="Phân bố của nhóm, không xếp hạng cá nhân" data={a.accountsByItemCount} name="Số tài khoản" />
      </div>
    </>)}</Gate>
  );
}

// ---------------- sync / administration ----------------
export function SyncStats({ source, runs }: { source: SourceStatus | null; runs: SyncRun[] | null }) {
  if (!source || !runs) return null;
  const total = source.datasets.reduce((a, d) => a + d.recordCount, 0);
  const failed = runs.filter((r) => r.status === "Failed").length;
  const byStatus = countBy(runs.map((r) => r.status));
  const ok = source.datasets.filter((d) => d.lastRun?.status === "Succeeded").length;
  return (
    <div className="stats-top">
      <div className="kpi-row">
        <KpiCard label="Bản ghi SYS đã đồng bộ" value={total} />
        <KpiCard label="Dataset đồng bộ tốt" value={`${ok}/${source.datasets.length}`} tone={ok === source.datasets.length ? "green" : "amber"} hint="theo lần chạy gần nhất" />
        <KpiCard label={`Lần chạy (${runs.length} gần nhất)`} value={runs.length} />
        <KpiCard label="Lần chạy lỗi" value={failed} tone={failed > 0 ? "red" : "green"} />
      </div>
      <div className="grid-2">
        <CodeBars title="Bản ghi theo dataset" subtitle="Số bản ghi đã đồng bộ" data={source.datasets.map((d) => ({ key: d.dataset, count: d.recordCount }))} name="Bản ghi" />
        <CodeDonut title="Kết quả các lần chạy gần nhất" subtitle="Trạng thái các lần đồng bộ" data={byStatus} />
      </div>
    </div>
  );
}

// ---------------- detail pages (counted from the rows already loaded) ----------------
export function DateSpans({ title, rows }: { title: string; rows: { label: string; from: string | null; to: string | null }[] }) {
  const DAY = 86_400_000;
  const day = (s: string | null) => { const m = s ? /^(\d{4})-(\d{2})-(\d{2})/.exec(s) : null; return m ? Date.UTC(+m[1], +m[2] - 1, +m[3]) / DAY : null; };
  const ok = rows.flatMap((r) => { const a = day(r.from), b = day(r.to); return a !== null && b !== null && b >= a ? [{ ...r, a, b }] : []; });
  if (ok.length === 0) return <Card title={title}><EmptyState title="SYS chưa trả đủ hai mốc ngày để vẽ" /></Card>;
  const today = day(new Date().toLocaleDateString("en-CA", { timeZone: "Asia/Ho_Chi_Minh" }))!;
  const min = Math.min(today, ...ok.map((r) => r.a)), max = Math.max(today, ...ok.map((r) => r.b));
  const data = ok.map((r) => ({ label: r.label, from: r.from, to: r.to, offset: r.a - min, span: Math.max(1, r.b - r.a) }));
  const fmt = (v: number) => { const x = new Date((min + v) * DAY); return `${String(x.getUTCDate()).padStart(2, "0")}/${String(x.getUTCMonth() + 1).padStart(2, "0")}/${String(x.getUTCFullYear()).slice(2)}`; };
  return (
    <ChartContainer title={title} subtitle="Đúng các ngày SYS trả về · đường đứt nét = hôm nay (giờ VN)" height={Math.max(150, ok.length * 54 + 60)}>
      <BarChart data={data} layout="vertical" margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" horizontal={false} />
        <XAxis type="number" domain={[0, max - min]} fontSize={11} tickFormatter={fmt} tickCount={6} />
        <YAxis type="category" dataKey="label" width={130} fontSize={11} interval={0} />
        <Tooltip content={({ payload }) => {
          const r = payload?.[0]?.payload as (typeof data)[number] | undefined;
          return r ? <div className="chart-tip"><b>{r.label}</b><div>{sysDate(r.from)} → {sysDate(r.to)}</div></div> : null;
        }} />
        <Bar isAnimationActive={false} dataKey="offset" stackId="t" fill="transparent" />
        <Bar isAnimationActive={false} dataKey="span" stackId="t" radius={[3, 3, 3, 3]}>{data.map((_, i) => <Cell key={i} fill={["#0d7c66", "#2f6fdb", "#8b5cf6"][i % 3]} />)}</Bar>
        <ReferenceLine x={today - min} stroke="#c8443f" strokeDasharray="4 3" />
      </BarChart>
    </ChartContainer>
  );
}

const bucketsOfDone = (vals: (string | null)[]) => {
  const order = ["0", "1–49", "50–99", "100", "(trống)"];
  const c = new Map<string, number>();
  for (const v of vals) {
    const x = v === null || v === "" || Number.isNaN(Number(v)) ? "(trống)" : Number(v) <= 0 ? "0" : Number(v) < 50 ? "1–49" : Number(v) < 100 ? "50–99" : "100";
    c.set(x, (c.get(x) ?? 0) + 1);
  }
  return order.filter((k) => c.has(k)).map((key) => ({ key, count: c.get(key)! }));
};

export function ProjectDetailStats({ plan, solutionTotal, items }: {
  plan: { total: number; done: number; overdue: number; inProgress: number; notStarted: number }; solutionTotal: number | null;
  items: { state: string; doneRatioRaw: string | null; stageName: string | null }[] | null;
}) {
  const states = items ? countBy(items.map((i) => i.state)) : [];
  return (
    <div className="stats-top">
      <div className="kpi-row">
        <KpiCard label="Mục kế hoạch" value={plan.total} />
        <KpiCard label="Hoàn thành" value={plan.done} tone="green" />
        <KpiCard label="Quá hạn" value={plan.overdue} tone={plan.overdue > 0 ? "red" : undefined} />
        <KpiCard label="Giải pháp thuộc dự án" value={solutionTotal ?? "—"} />
      </div>
      {items && items.length > 0 && (
        <div className="grid-2">
          <StateDonut title="Mục kế hoạch theo tình trạng" subtitle="Suy ra từ PlanDueDate / DoneRatio" data={states} meta={ITEM_STATES} order={ITEM_STATE_ORDER} />
          <CodeBars title="Mục kế hoạch theo DoneRatio" subtitle="Nhóm theo khoảng giá trị DoneRatio" data={bucketsOfDone(items.map((i) => i.doneRatioRaw))} />
        </div>
      )}
    </div>
  );
}

export function SolutionDetailStats({ s }: { s: { state: string; daysOverdue: number; projects: unknown[]; planStartDate: string | null; planDueDate: string | null; planFinishDate: string | null; actualStartDate: string | null; actualDueDate: string | null; extra?: { startDate: string | null; finishDate: string | null } | null } }) {
  return (
    <div className="stats-top">
      <div className="kpi-row">
        <KpiCard label="Tình trạng (suy ra)" value={ITEM_STATES[s.state]?.label ?? s.state} tone={s.state === "Overdue" ? "red" : s.state === "Completed" ? "green" : undefined} />
        <KpiCard label="Số ngày quá hạn" value={s.state === "Overdue" ? s.daysOverdue : "—"} tone={s.state === "Overdue" ? "red" : undefined} />
        <KpiCard label="Dự án liên kết" value={s.projects.length} />
        <KpiCard label="Đã có ActualDueDate" value={s.actualDueDate ? "Có" : "Chưa"} />
      </div>
      <DateSpans title="Mốc thời gian của giải pháp" rows={[
        { label: "Kế hoạch (PlanStart → PlanDue)", from: s.planStartDate, to: s.planDueDate },
        { label: "Kế hoạch (StartDate → FinishDate)", from: s.extra?.startDate ?? null, to: s.extra?.finishDate ?? null },
        { label: "Thực tế (ActualStart → ActualDue)", from: s.actualStartDate, to: s.actualDueDate },
      ]} />
    </div>
  );
}

export function RequirementDetailStats({ solutions }: { solutions: { state: string }[] }) {
  const states = countBy(solutions.map((s) => s.state));
  return (
    <div className="stats-top">
      <div className="kpi-row">
        <KpiCard label="Giải pháp thuộc yêu cầu" value={solutions.length} />
        <KpiCard label="Quá hạn" value={n(states, "Overdue")} tone={n(states, "Overdue") > 0 ? "red" : undefined} />
        <KpiCard label="Hoàn thành" value={n(states, "Completed")} tone="green" />
        <KpiCard label="Còn hạn / chưa có hạn" value={n(states, "NotDue") + n(states, "DueToday") + n(states, "Unknown")} />
      </div>
      {solutions.length > 0 && <StateDonut title="Giải pháp của yêu cầu theo tình trạng" subtitle="Suy ra từ PlanDueDate / ActualDueDate" data={states} meta={ITEM_STATES} order={ITEM_STATE_ORDER} />}
    </div>
  );
}

export function EmployeeDetailStats({ load, projects, solutions }: { load: { projects: number; solutions: number; requirements: number; solutionsOverdue: number; projectsManaged?: number }; projects: { state: string | null }[]; solutions: { state: string | null }[] }) {
  return (
    <div className="stats-top">
      <div className="kpi-row">
        <KpiCard label="Dự án tham gia" value={load.projects} hint={"quản lý: " + (load.projectsManaged ?? 0)} />
        <KpiCard label="Giải pháp nhận" value={load.solutions} />
        <KpiCard label="Giải pháp quá hạn" value={load.solutionsOverdue} tone={load.solutionsOverdue > 0 ? "red" : undefined} />
        <KpiCard label="Yêu cầu nhận" value={load.requirements} />
      </div>
      <div className="grid-3">
        <CodeBars title="Số bản ghi liên quan" data={[{ key: "Dự án tham gia", count: load.projects }, { key: "Giải pháp", count: load.solutions }, { key: "Yêu cầu", count: load.requirements }]} subtitle="Số bản ghi, không phải đánh giá" name="Số bản ghi" />
        <StateDonut title="Giải pháp theo tình trạng" subtitle="Suy ra từ PlanDueDate / ActualDueDate" data={countBy(solutions.map((s) => s.state))} meta={ITEM_STATES} order={ITEM_STATE_ORDER} />
        <StateDonut title="Dự án theo tình trạng" subtitle="Suy ra từ kế hoạch" data={countBy(projects.map((p) => p.state))} meta={PROJECT_STATES} order={PROJECT_STATE_ORDER} />
      </div>
    </div>
  );
}

/** Top block of modules that still lack their own data source: shows what IS synced and related to them. */
export function RelatedStats({ kpis }: { kpis: "workload" | "reports" | "notifications" }) {
  const res = useAsync(sysApi.summary, []);
  return (
    <Gate res={res} ok={hasSummary}>{(s) => (<>
      <div className="kpi-row">
        {kpis === "workload" && <>
          <KpiCard label="Mục kế hoạch đã đồng bộ" value={s.planItems} to="/tasks" />
          <KpiCard label="Dự án có kế hoạch" value={s.projects - n(s.projectsByState, "NoPlan")} />
          <KpiCard label="Nhật ký làm việc" value="Chưa có" hint="chờ contract SYS" tone="amber" />
        </>}
        {kpis === "reports" && <>
          <KpiCard label="Dự án" value={s.projects} to="/projects" />
          <KpiCard label="Giải pháp" value={s.solutions} to="/solutions" />
          <KpiCard label="Yêu cầu khách hàng" value={s.requirements} to="/requirements" />
        </>}
        {kpis === "notifications" && <>
          <KpiCard label="Mục kế hoạch quá hạn" value={n(s.planItemsByState, "Overdue")} tone="red" to="/overdue" />
          <KpiCard label="Giải pháp quá hạn" value={n(s.solutionsByState, "Overdue")} tone="red" to="/solutions?state=Overdue" />
          <KpiCard label="Dự án có việc quá hạn" value={n(s.projectsByState, "HasOverdue")} tone="red" to="/projects?state=HasOverdue" />
        </>}
      </div>
      <div className="grid-3">
        <StateDonut title="Dự án theo tình trạng" subtitle="Dữ liệu đã đồng bộ" data={s.projectsByState} meta={PROJECT_STATES} order={PROJECT_STATE_ORDER} to={(k) => "/projects?state=" + k} />
        <StateDonut title="Giải pháp theo tình trạng" subtitle="Dữ liệu đã đồng bộ" data={s.solutionsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={(k) => "/solutions?state=" + k} />
        <StateDonut title="Mục kế hoạch theo tình trạng" subtitle="Dữ liệu đã đồng bộ" data={s.planItemsByState} meta={ITEM_STATES} order={ITEM_STATE_ORDER} to={(k) => "/tasks?state=" + k} />
      </div>
    </>)}</Gate>
  );
}
