import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { Bar, BarChart, CartesianGrid, Legend, ReferenceLine, Tooltip, XAxis, YAxis } from "recharts";
import { Card, ChartContainer, EmptyState, ErrorState, KpiCard, LoadingState, PageHeader } from "../../shared/components/ui";
import { FilterBar, SearchInput } from "../../shared/components/filters";
import { sysApi, sysDate, useAsync, type AccountWorkload, type WorkloadWeek } from "./sysApi";
import { CodeBars } from "./SysCharts";

// Descriptive workload per SYS user account (decision D-016). No ranking, no score: the list is ordered by name only and every number is a
// count of PLANNED work (PlanStartDate..PlanDueDate; 'công việc' = plan item without children). History (episodes, on-time / late) exists only since tracking started.

const wk = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;
const RANGES = [
  { id: "short", label: "4 tuần trước · 8 tuần sau", back: 4, ahead: 8 },
  { id: "mid", label: "8 tuần trước · 16 tuần sau", back: 8, ahead: 16 },
  { id: "long", label: "12 tuần trước · 26 tuần sau", back: 12, ahead: 26 },
];

function WeeklyChart({ title, weeks, threshold, today }: { title: string; weeks: WorkloadWeek[]; threshold: number | null; today: string }) {
  const data = weeks.map((w) => ({ ...w, label: wk(w.weekStart) }));
  const monday = (() => { const d = new Date(today + "T00:00:00Z"); d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7)); return d.toISOString().slice(0, 10); })();
  return (
    <ChartContainer title={title} subtitle={"Công việc có thời gian kế hoạch (từ ngày bắt đầu đến ngày đến hạn) rơi vào tuần đó · tuần tính từ thứ Hai (dd/MM) · đường đỏ = tuần này" + (threshold != null ? ` · đường cam = ngưỡng ${threshold} việc cùng lúc` : "")} height={300}>
      <BarChart data={data} margin={{ top: 8, right: 8, left: -8, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" vertical={false} />
        <XAxis dataKey="label" fontSize={11} interval={0} angle={-50} textAnchor="end" height={48} />
        <YAxis allowDecimals={false} fontSize={11} />
        <Tooltip />
        <Legend />
        <Bar isAnimationActive={false} dataKey="planned" name="Việc đang chạy trong tuần" fill="#2f6fdb" radius={[3, 3, 0, 0]} />
        <Bar isAnimationActive={false} dataKey="dueInWeek" name="Đến hạn trong tuần" fill="#e0a030" radius={[3, 3, 0, 0]} />
        {data.some((d) => d.weekStart === monday) && <ReferenceLine x={wk(monday)} stroke="#c8443f" strokeDasharray="4 3" />}
        {threshold != null && <ReferenceLine y={threshold} stroke="#d97706" strokeDasharray="6 3" />}
      </BarChart>
    </ChartContainer>
  );
}

export function SysWorkloadPage() {
  const [range, setRange] = useState("mid");
  const r = RANGES.find((x) => x.id === range)!;
  const res = useAsync(() => sysApi.workload(r.back, r.ahead), [range]);
  const [q, setQ] = useState("");
  if (res.loading) return <LoadingState label="Đang tính workload từ dữ liệu kế hoạch đã đồng bộ…" />;
  if (res.error) return res.error.status === 401 || res.error.status === 403 ? <ErrorState message={res.error.message} onRetry={res.reload} /> : <ErrorState message={res.error.message} onRetry={res.reload} />;
  const w = res.data!;
  const rows = w.accounts.filter((a) => !q.trim() || (a.name ?? "").toLowerCase().includes(q.trim().toLowerCase()) || a.id.toLowerCase().includes(q.trim().toLowerCase()));
  const thisWeek = w.departmentWeeks.find((x) => x.weekStart <= w.today && w.today <= new Date(new Date(x.weekStart + "T00:00:00Z").getTime() + 6 * 86400000).toISOString().slice(0, 10));
  const overdue = w.overdueAging.reduce((n, b) => n + b.count, 0);
  const since = w.tracking.startedAt ? sysDate(w.tracking.startedAt) : null;
  const peakBands = [["0–2", 0, 2], ["3–5", 3, 5], ["6–10", 6, 10], ["Trên 10", 11, Infinity]] as const;
  const peakDist = peakBands.map(([key, lo, hi]) => ({ key, count: w.accounts.filter((a) => a.peakPlanned >= lo && a.peakPlanned <= hi).length }));
  return (
    <>
      <PageHeader title="Workload theo tài khoản phụ trách" description="Khối lượng công việc kế hoạch và việc quá hạn của từng tài khoản SYS. Công việc là mục kế hoạch cụ thể (mục không có mục con); giai đoạn và hạng mục cha không được đếm. Số liệu mô tả, sắp theo tên; không xếp hạng, không chấm điểm." />
      <div className="stats-top">
        <div className="kpi-row">
          <KpiCard label="Tài khoản có việc được giao" value={w.accounts.length} />
          <KpiCard label="Việc đang chạy trong tuần này" value={thisWeek?.planned ?? 0} hint={"đến hạn trong tuần: " + (thisWeek?.dueInWeek ?? 0)} />
          <KpiCard label="Việc quá hạn (chưa xong)" value={overdue} tone={overdue > 0 ? "red" : undefined} to="/overdue" />
          <KpiCard label="Ngưỡng số việc cùng lúc" value={w.threshold ?? "Chưa đặt"} hint={w.threshold == null ? "chờ Product Owner duyệt" : "việc cùng lúc / tuần / tài khoản"} />
          <KpiCard label="Lịch sử theo dõi từ" value={since ?? "Chưa có"} hint={w.tracking.itemsTracked + " việc đã ghi nhận"} />
        </div>
        <div className="grid-3">
          <WeeklyChart title="Phòng: khối lượng theo tuần" weeks={w.departmentWeeks} threshold={null} today={w.today} />
          <CodeBars title="Việc quá hạn theo số ngày trễ" subtitle="Số việc đã quá hạn, chia theo số ngày đã trễ" data={w.overdueAging} name="Số việc" />
          <CodeBars title="Số tài khoản theo số việc cùng lúc cao nhất" subtitle="Mỗi tài khoản tính một lần theo tuần bận nhất của họ; không xếp hạng cá nhân" data={peakDist} name="Số tài khoản" />
        </div>
      </div>
      <FilterBar>
        <SearchInput value={q} onChange={setQ} placeholder="Tìm theo tên tài khoản hoặc SYS UserId" />
        <label className="field"><span>Khoảng thời gian</span>
          <select value={range} onChange={(e) => setRange(e.target.value)}>{RANGES.map((x) => <option key={x.id} value={x.id}>{x.label}</option>)}</select>
        </label>
      </FilterBar>
      <div className="card flush">
        {rows.length === 0 ? <EmptyState title="Không có tài khoản phù hợp" /> : (
          <div className="table-scroll"><table className="table">
            <thead><tr>
              <th className="stt">STT</th><th>Tài khoản SYS</th><th>Công việc được giao</th><th>Chưa xong</th><th>Quá hạn</th><th>Hoàn thành</th><th>Không tính</th><th>Chưa có hạn</th>
              <th>Số việc cùng lúc cao nhất</th><th>Việc trong tuần này</th>{w.threshold != null && <th>Số tuần vượt ngưỡng</th>}
              <th title={since ? "Tính từ " + since : undefined}>Số lần bị trễ hạn</th><th>Xong đúng hạn / xong muộn</th>
            </tr></thead>
            <tbody>{rows.map((a, i) => <Row key={a.id} a={a} i={i} showThr={w.threshold != null} />)}</tbody>
          </table></div>
        )}
      </div>
    </>
  );
}

function Row({ a, i, showThr }: { a: AccountWorkload; i: number; showThr: boolean }) {
  const h = a.history;
  return (
    <tr>
      <td className="stt">{i + 1}</td>
      <td><Link className="ent-link" to={"/workload/" + encodeURIComponent(a.id)}>{a.name ?? "(chưa có tên)"}</Link></td>
      <td>{a.leafItems}</td><td>{a.unfinished}</td>
      <td>{a.overdue > 0 ? <b className="late">{a.overdue}</b> : 0}</td>
      <td>{a.completed}</td><td>{a.excluded}</td><td>{a.noDueDate}</td>
      <td>{a.peakPlanned}{a.peakWeekStart && <small className="muted"> (tuần {wk(a.peakWeekStart)})</small>}</td>
      <td>{a.thisWeekPlanned}</td>
      {showThr && <td>{a.weeksAboveThreshold ?? "—"}</td>}
      <td>{h.overdueEpisodes}{h.itemsBecameOverdue > 0 && <small className="muted"> ({h.itemsBecameOverdue} mục)</small>}</td>
      <td>{h.doneOnTime} / {h.doneLate}</td>
    </tr>
  );
}

export function SysWorkloadDetailPage() {
  const { id = "" } = useParams();
  const [range, setRange] = useState("mid");
  const r = RANGES.find((x) => x.id === range)!;
  const res = useAsync(() => sysApi.workloadAccount(id, r.back, r.ahead), [id, range]);
  if (res.loading) return <LoadingState label="Đang tính workload…" />;
  if (res.error) return res.error.status === 404
    ? <><EmptyState title="Không có việc nào được giao cho tài khoản này" hint="ID không có trong các mục kế hoạch đã đồng bộ." /><Link className="btn" to="/workload">Về danh sách</Link></>
    : <ErrorState message={res.error.message} onRetry={res.reload} />;
  const d = res.data!; const a = d.account; const h = a.history;
  const since = d.tracking.startedAt ? sysDate(d.tracking.startedAt) : null;
  return (
    <>
      <PageHeader title={a.name ?? "(chưa có tên)"} description={"Tài khoản SYS · UserId " + a.id}
        actions={<><Link className="btn" to={"/tasks?assignee=" + encodeURIComponent(a.id)}>Các mục kế hoạch</Link> <Link className="btn" to="/workload">← Danh sách</Link></>} />
      <div className="stats-top">
        <div className="kpi-row">
          <KpiCard label="Công việc được giao" value={a.leafItems} />
          <KpiCard label="Chưa hoàn thành" value={a.unfinished} />
          <KpiCard label="Quá hạn" value={a.overdue} tone={a.overdue > 0 ? "red" : undefined} />
          <KpiCard label="Số việc cùng lúc cao nhất" value={a.peakPlanned} hint={a.peakWeekStart ? "tuần " + wk(a.peakWeekStart) : undefined} />
          <KpiCard label="Việc trong tuần này" value={a.thisWeekPlanned} />
        </div>
        <WeeklyChart title="Khối lượng theo tuần" weeks={d.weeks} threshold={d.threshold} today={d.today} />
        <div className="grid-2">
          <CodeBars title="Việc quá hạn theo số ngày trễ" subtitle="Số việc đã quá hạn của tài khoản, chia theo số ngày đã trễ" data={d.overdueAging} name="Số việc" />
          <CodeBars title="Số việc đến hạn theo tháng" subtitle="Theo ngày đến hạn kế hoạch (PlanDueDate)" data={d.dueByMonth} name="Số việc" months />
        </div>
      </div>
      <Card title="Lịch sử trễ hạn và hoàn thành" subtitle={since ? "Ghi nhận từ " + since + " · " + d.tracking.itemsTracked + " việc của cả phòng" : "Chưa có lịch sử"}>
        <div className="kpi-row">
          <KpiCard label="Số lần bị trễ hạn" value={h.overdueEpisodes} hint={h.itemsBecameOverdue + " việc khác nhau"} />
          <KpiCard label="Đã trễ sẵn khi bắt đầu theo dõi" value={h.alreadyOverdueAtStart} hint="không tính vào số lần trễ" />
          <KpiCard label="Hoàn thành đúng hạn" value={h.doneOnTime} tone="green" />
          <KpiCard label="Hoàn thành muộn" value={h.doneLate} tone={h.doneLate > 0 ? "amber" : undefined} />
          <KpiCard label="Đã xong từ trước khi theo dõi" value={h.doneBeforeTracking} hint="không biết xong đúng hạn hay muộn" />
        </div>
      </Card>
      <FilterBar>
        <label className="field"><span>Khoảng thời gian</span>
          <select value={range} onChange={(e) => setRange(e.target.value)}>{RANGES.map((x) => <option key={x.id} value={x.id}>{x.label}</option>)}</select>
        </label>
      </FilterBar>
    </>
  );
}
