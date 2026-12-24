import { Fragment, useState } from "react";
import { Link } from "react-router-dom";
import { Badge, Card, EmptyState, ErrorState, KpiCard, LoadingState, PageHeader, Tabs } from "../../shared/components/ui";
import { CodeDonut } from "./SysCharts";
import { ApiError, instantVn, sysApi, sysDate, useAsync, type HrmLinkRow, type HrmLinkStatus, type HrmMeetingState, type HrmTaskState } from "./sysApi";

type Tone = "green" | "red" | "amber" | "blue" | "gray";
const STATUS: Record<HrmLinkStatus, { label: string; tone: Tone }> = {
  Proposed: { label: "Chờ duyệt", tone: "amber" },
  Approved: { label: "Đã duyệt", tone: "green" },
  Ambiguous: { label: "Trùng tên, cần chọn", tone: "blue" },
  Unmatched: { label: "Chưa nối", tone: "gray" },
  Rejected: { label: "Đã từ chối", tone: "red" },
};
const ORDER: HrmLinkStatus[] = ["Proposed", "Ambiguous", "Approved", "Unmatched", "Rejected"];

/** One person per line: "ID<tab|;|,|>Họ tên". Lines that do not fit are counted, never guessed. */
export function parseHrmList(text: string): { employees: { id: string; name: string }[]; skipped: number } {
  const employees: { id: string; name: string }[] = [];
  let skipped = 0;
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    if (!line) continue;
    const m = /^([^\t;,|]+)[\t;,|]\s*(.+)$/.exec(line);
    if (!m) { skipped++; continue; }
    employees.push({ id: m[1]!.trim(), name: m[2]!.trim() });
  }
  return { employees, skipped };
}

/** HRM login has a captcha, so a person pastes the session token here. It is sent once, stored encrypted and never shown again. */
export function HrmTokenCard({ onSaved }: { onSaved?: () => void }) {
  const status = useAsync(sysApi.hrmToken, []);
  const [token, setToken] = useState("");
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const d = status.data;

  async function save() {
    setBusy(true); setMessage(null);
    try {
      await sysApi.hrmSaveToken(token);
      setToken(""); setMessage({ ok: true, text: "Đã lưu token. Bấm \"Đọc từ HRM\" để dùng." });
      status.reload(); onSaved?.();
    } catch (e) {
      const bad = e instanceof ApiError && e.status === 400;
      setMessage({ ok: false, text: bad ? "Token không hợp lệ (trống, có khoảng trắng bên trong hoặc quá dài)." : e instanceof Error ? e.message : String(e) });
    } finally { setBusy(false); }
  }

  return (
    <Card title="Token đăng nhập HRM" subtitle="Dán access_token lấy từ trình duyệt đang đăng nhập HRM">
      <form className="account-form" onSubmit={(e) => { e.preventDefault(); void save(); }}>
        <label>Token HRM<input type="password" value={token} onChange={(e) => setToken(e.target.value)} autoComplete="off" aria-label="Token HRM" placeholder={d?.source === "app" ? "Đã lưu (dán để đổi)" : ""} /></label>
        <div className="account-actions">
          <button type="submit" className="btn primary" disabled={busy || token.trim().length === 0 || d?.canSave === false}>{busy ? "Đang lưu…" : "Lưu token"}</button>
          {d && <span className={d.rejected ? "account-bad" : "muted"}>
            {d.rejected ? "HRM đã từ chối token này (hết hạn?). Dán token mới."
              : d.source === "app" ? `Đã lưu${d.updatedAt ? ` lúc ${instantVn(d.updatedAt)}` : ""}`
              : d.source === "env" ? "Đang dùng token trong .env" : "Chưa có token"}
          </span>}
        </div>
      </form>
      {message && <p role="status" className={message.ok ? "account-ok" : "account-bad"}>{message.text}</p>}
      {d && !d.canSave && <p className="account-bad">Máy chủ chưa cấu hình cơ sở dữ liệu nên chưa lưu được.</p>}
    </Card>
  );
}

const TASK_STATE: Record<HrmTaskState, { label: string; tone: "red" | "blue" | "green" }> = {
  Overdue: { label: "Quá hạn", tone: "red" }, Open: { label: "Đang mở", tone: "blue" }, Done: { label: "Hoàn thành", tone: "green" },
};

const MEETING_STATE: Record<HrmMeetingState, { label: string; tone: "red" | "blue" | "green" | "gray" }> = {
  Upcoming: { label: "Sắp diễn ra", tone: "blue" }, Past: { label: "Đã diễn ra", tone: "green" }, Cancelled: { label: "Đã hủy", tone: "gray" },
};

type WorkRow = { key: string; id: string; kind: "task" | "meeting"; sort: number; code: string; title: string; status: string; badge: { label: string; tone: string }; start: string | null; due: string | null; extra: string; group: string };

/**
 * HRM tasks and meetings of one SYS employee, shown only through a link a person approved. Read-only: people keep updating in HRM.
 * Every row is marked "(HRM)" and highlighted blue so it is never mistaken for SYS data.
 */
export function HrmTasksCard({ sysEmployeeId }: { sysEmployeeId: string }) {
  const res = useAsync(() => Promise.all([sysApi.hrmTasks(sysEmployeeId), sysApi.hrmMeetings(sysEmployeeId)]), [sysEmployeeId]);
  const [tab, setTab] = useState<"all" | "task" | "meeting">("all");
  const [open, setOpen] = useState<string | null>(null);
  if (res.loading) return <Card title="Công việc & lịch họp (HRM)"><LoadingState label="Đang tải…" /></Card>;
  if (res.error || !res.data) return <Card title="Công việc & lịch họp (HRM)"><ErrorState message={res.error?.message ?? "Lỗi"} onRetry={res.reload} /></Card>;
  const [t, m] = res.data;
  if (!t.linked && !m.linked) return (
    <Card title="Công việc & lịch họp (HRM)">
      <EmptyState title="Chưa nối với nhân viên HRM" hint="Duyệt ánh xạ nhân viên này ở trang Ánh xạ nhân viên HRM thì công việc và lịch họp HRM mới hiện ở đây." />
      <Link className="btn" to="/hrm-links">Mở trang ánh xạ</Link>
    </Card>
  );
  const taskOrder = { Overdue: 0, Open: 1, Done: 2 } as const;
  const meetingOrder = { Upcoming: 0, Past: 1, Cancelled: 2 } as const;
  const rows: WorkRow[] = [
    ...t.items.map((x, i): WorkRow => ({ key: "t" + x.hrmTaskId, id: x.hrmTaskId, kind: "task", sort: taskOrder[x.state] * 100000 + i, code: x.code ?? x.hrmTaskId, title: x.title ?? "—", status: x.statusText ?? "—",
      badge: TASK_STATE[x.state], start: x.startDate, due: x.dueDate ? sysDate(x.dueDate) + (x.dueTime ? " " + x.dueTime : "") : null, extra: x.solutionCode ?? x.prospectiveProjectCode ?? "—", group: x.workspaceName ?? "—" })),
    ...m.items.map((x, i): WorkRow => ({ key: "m" + x.hrmMeetingId, id: x.hrmMeetingId, kind: "meeting", sort: meetingOrder[x.state] * 100000 + i, code: x.code ?? x.hrmMeetingId, title: x.name ?? "—", status: x.statusName ?? "—",
      badge: MEETING_STATE[x.state], start: x.startDate, due: x.startDate ? sysDate(x.startDate) + (x.startTime ? " " + x.startTime : "") : null, extra: x.roomName ?? x.location ?? "—", group: "—" })),
  ];
  const shown = rows.filter((r) => tab === "all" || r.kind === tab).sort((a, b) => a.sort - b.sort);
  const tc = t.counts, mc = m.counts;
  return (
    <Card title="Công việc & lịch họp (HRM)" subtitle={`${tc.total} việc · ${mc.total} cuộc họp · đọc từ HRM ${instantVn(t.lastImportedAt ?? m.lastImportedAt)}`}>
      <div className="kpi-row">
        <KpiCard label="Việc (HRM)" value={tc.total} />
        <KpiCard label="Việc đang mở" value={tc.open} tone="blue" />
        <KpiCard label="Việc quá hạn" value={tc.overdue} tone={tc.overdue ? "red" : undefined} />
        <KpiCard label="Việc hoàn thành" value={tc.done} tone="green" />
        <KpiCard label="Họp sắp tới" value={mc.upcoming} tone="blue" />
        <KpiCard label="Họp đã diễn ra" value={mc.past} />
      </div>
      <Tabs value={tab} onChange={setTab} tabs={[
        { id: "all" as const, label: "Tất cả", count: rows.length }, { id: "task" as const, label: "Công việc", count: tc.total }, { id: "meeting" as const, label: "Lịch họp", count: mc.total },
      ]} />
      {shown.length === 0 ? <EmptyState title="Không có mục nào trên HRM" /> : (
        <div className="table-wrap"><table className="table">
          <thead><tr><th>Loại</th><th>Mã</th><th>Nội dung</th><th>Trạng thái HRM</th><th>Tình trạng</th><th>Bắt đầu</th><th>Hạn / giờ họp</th><th>Giải pháp · dự án / phòng</th><th>Nhóm HRM</th></tr></thead>
          <tbody>{shown.map((r) => (
            <Fragment key={r.key}>
              <tr className="row-hrm row-click" onClick={() => setOpen(open === r.key ? null : r.key)} aria-expanded={open === r.key}>
                <td>{open === r.key ? "▾" : "▸"} {r.kind === "task" ? "Công việc" : "Họp"} <b className="tag-hrm">(HRM)</b></td>
                <td><code>{r.code}</code></td><td>{r.title} <b className="tag-hrm">(HRM)</b></td><td>{r.status}</td>
                <td><Badge tone={r.badge.tone as "red" | "blue" | "green" | "gray"}>{r.badge.label}</Badge></td>
                <td>{sysDate(r.start)}</td><td>{r.due ?? "—"}</td><td>{r.extra}</td><td>{r.group}</td>
              </tr>
              {open === r.key && <tr className="row-hrm"><td colSpan={9}><HrmDetailPanel kind={r.kind} id={r.id} /></td></tr>}
            </Fragment>))}</tbody>
        </table></div>)}
    </Card>
  );
}

/** Content of one HRM task / meeting, read live from HRM when a row is opened (nothing is stored, nothing is written back). */
function HrmDetailPanel({ kind, id }: { kind: "task" | "meeting"; id: string }) {
  const res = useAsync(() => (kind === "task" ? sysApi.hrmTaskDetail(id) : sysApi.hrmMeetingDetail(id)), [kind, id]);
  if (res.loading) return <LoadingState label="Đang đọc chi tiết từ HRM…" />;
  if (res.error || !res.data) {
    const status = res.error instanceof ApiError ? res.error.status : 0;
    return <ErrorState message={status === 409 ? "Chưa có token HRM. Dán token ở trang Ánh xạ nhân viên HRM."
      : status === 502 ? "HRM từ chối token (hết hạn?) hoặc không phản hồi. Dán token mới rồi mở lại." : res.error?.message ?? "Lỗi"} onRetry={res.reload} />;
  }
  const d = res.data;
  return (
    <div className="hrm-detail">
      <h4>{d.title ?? d.code ?? d.id} <b className="tag-hrm">(HRM)</b></h4>
      <dl className="hrm-fields">{d.fields.map((f) => <div key={f.label}><dt>{f.label}</dt><dd>{f.value}</dd></div>)}</dl>
      {d.texts.map((t) => <div key={t.label}><b>{t.label}</b><p className="hrm-text">{t.text}</p></div>)}
      {d.lists.map((l) => <div key={l.title}><b>{l.title} ({l.items.length})</b><ul>{l.items.map((x, i) => <li key={i}>{x}</li>)}</ul></div>)}
      {d.texts.length === 0 && d.lists.length === 0 && <p>HRM không có nội dung mô tả cho mục này.</p>}
    </div>
  );
}

function TaskImportCard() {
  const sum = useAsync(sysApi.hrmTaskSummary, []);
  const meet = useAsync(sysApi.hrmMeetingSummary, []);
  const [busy, setBusy] = useState<"task" | "meeting" | "group" | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const d = sum.data, md = meet.data;

  async function run(kind: "task" | "meeting" | "group") {
    setBusy(kind); setMessage(null);
    try {
      if (kind === "group") {
        const g = await sysApi.hrmImportWorkspaces();
        setMessage({ ok: g.complete, text: `Đã đọc ${g.workspaces} nhóm (${g.withTasks} nhóm có việc, bỏ qua ${g.skipped} nhóm không có quyền): ${g.fetched} việc, thêm ${g.added}, cập nhật ${g.updated}.${g.complete ? "" : ` Chưa đủ (${g.stoppedBy}).`}` });
        return;
      }
      const r = kind === "task" ? await sysApi.hrmImportTasks() : await sysApi.hrmImportMeetings();
      setMessage({ ok: r.complete, text: `Đã đọc ${r.fetched} ${kind === "task" ? "việc" : "cuộc họp"} qua ${r.pages} trang: thêm ${r.added}, cập nhật ${r.updated}.${r.complete ? "" : ` Dừng giữa chừng (${r.stoppedBy}).`}` });
    } catch (e) {
      const status = e instanceof ApiError ? e.status : 0;
      setMessage({ ok: false, text: status === 409 ? "Chưa có token HRM. Dán token ở khung bên trên."
        : status === 502 ? "HRM từ chối token (hết hạn?) hoặc không phản hồi. Dán token mới ở khung bên trên." : e instanceof Error ? e.message : String(e) });
    } finally { setBusy(null); sum.reload(); meet.reload(); }
  }

  return (
    <Card title="Công việc & lịch họp HRM" subtitle={d?.lastImportedAt || md?.lastImportedAt ? `Đọc lần cuối: ${instantVn(d?.lastImportedAt ?? md?.lastImportedAt)}` : "Chưa đọc lần nào"}>
      {(d || md) && <div className="kpi-row">
        {d && <KpiCard label="Việc đã đọc" value={d.counts.total} />}
        {d && <KpiCard label="Việc quá hạn" value={d.counts.overdue} tone={d.counts.overdue ? "red" : undefined} />}
        {d && <KpiCard label="Người được giao việc đã nối SYS" value={d.linkedAssignees} tone="green" />}
        {md && <KpiCard label="Cuộc họp đã đọc" value={md.counts.total} />}
        {md && <KpiCard label="Họp sắp tới" value={md.counts.upcoming} tone="blue" />}
        {md && <KpiCard label="Người dự họp đã nối SYS" value={md.linkedParticipants} tone="green" />}
      </div>}
      <div className="account-actions">
        <button type="button" className="btn primary" disabled={!!busy} onClick={() => void run("task")}>{busy === "task" ? "Đang đọc…" : "Đọc công việc từ HRM"}</button>
        <button type="button" className="btn primary" disabled={!!busy} onClick={() => void run("group")}>{busy === "group" ? "Đang đọc…" : "Đọc việc theo nhóm HRM"}</button>
        <button type="button" className="btn primary" disabled={!!busy} onClick={() => void run("meeting")}>{busy === "meeting" ? "Đang đọc…" : "Đọc lịch họp từ HRM"}</button>
      </div>
      {message && <p role="status" className={message.ok ? "account-ok" : "account-bad"}>{message.text}</p>}
    </Card>
  );
}

function ImportCard({ onDone }: { onDone: () => void }) {
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const parsed = parseHrmList(text);

  async function fromHrm() {
    setBusy(true); setMessage(null);
    try {
      const s = await sysApi.hrmImport();
      setMessage({ ok: true, text: `Đã đọc HRM và đối chiếu ${s.total} người: ${s.proposed} chờ duyệt, ${s.ambiguous} trùng tên, ${s.unmatched} chưa nối.` });
      onDone();
    } catch (e) {
      const status = e instanceof ApiError ? e.status : 0;
      const why = status === 409 ? "Chưa có token HRM. Dán token ở khung 'Token đăng nhập HRM' bên cạnh."
        : status === 502 ? "HRM từ chối token (hết hạn?) hoặc không phản hồi. Dán token mới ở khung 'Token đăng nhập HRM'."
        : e instanceof Error ? e.message : String(e);
      setMessage({ ok: false, text: why });
    } finally { setBusy(false); }
  }

  async function submit() {
    setBusy(true); setMessage(null);
    try {
      const s = await sysApi.hrmPropose(parsed.employees);
      setMessage({ ok: true, text: `Đã đối chiếu ${parsed.employees.length} người: ${s.proposed} chờ duyệt, ${s.ambiguous} trùng tên, ${s.unmatched} chưa nối.` });
      setText(""); onDone();
    } catch (e) { setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) }); }
    finally { setBusy(false); }
  }

  return (
    <Card title="Nhập danh sách nhân viên HRM" subtitle="Mỗi dòng: ID HRM, dấu tab / ; / , rồi họ tên">
      <textarea className="hrm-input" rows={6} value={text} onChange={(e) => setText(e.target.value)} aria-label="Danh sách nhân viên HRM" placeholder={"1610;Nguyễn Đức Tuấn\n1114;Phan Quốc Huy"} />
      <div className="account-actions">
        <button type="button" className="btn" disabled={busy} onClick={() => void fromHrm()}>Đọc từ HRM</button>
        <button type="button" className="btn primary" disabled={busy || parsed.employees.length === 0} onClick={() => void submit()}>
          {busy ? "Đang đối chiếu…" : `Đối chiếu ${parsed.employees.length} người với SYS`}
        </button>
        {parsed.skipped > 0 && <span className="muted">{parsed.skipped} dòng không đúng định dạng sẽ bị bỏ qua</span>}
      </div>
      {message && <p role="status" className={message.ok ? "account-ok" : "account-bad"}>{message.text}</p>}
    </Card>
  );
}

function Row({ row, onChanged }: { row: HrmLinkRow; onChanged: () => void }) {
  const [pick, setPick] = useState(row.candidates[0]?.id ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const st = STATUS[row.status];

  async function act(fn: () => Promise<unknown>) {
    setBusy(true); setError(null);
    try { await fn(); onChanged(); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); }
  }

  return (
    <tr>
      <td><code>{row.hrmEmployeeId}</code></td>
      <td>{row.hrmName ?? "(chưa có tên)"}</td>
      <td><Badge tone={st.tone}>{st.label}</Badge></td>
      <td>
        {row.sysEmployeeId
          ? <><Link className="ent-link" to={"/employees/" + encodeURIComponent(row.sysEmployeeId)}>{row.sysName ?? row.sysEmployeeId}</Link> {row.sysCode && <span className="muted">({row.sysCode})</span>}</>
          : row.status === "Ambiguous"
            ? <select aria-label={`Chọn nhân viên SYS cho ${row.hrmName ?? row.hrmEmployeeId}`} value={pick} onChange={(e) => setPick(e.target.value)}>
                {row.candidates.map((c) => <option key={c.id} value={c.id}>{c.name ?? c.id} · {c.id.slice(0, 8)}…</option>)}
              </select>
            : "—"}
      </td>
      <td className="muted">{row.decidedAt ? `${row.decidedBy ?? ""} · ${instantVn(row.decidedAt)}` : "—"}</td>
      <td>
        {row.status === "Proposed" && <>
          <button className="btn primary" disabled={busy} onClick={() => void act(() => sysApi.hrmApprove(row.hrmEmployeeId))}>Duyệt</button>{" "}
          <button className="btn" disabled={busy} onClick={() => void act(() => sysApi.hrmReject(row.hrmEmployeeId))}>Từ chối</button>
        </>}
        {row.status === "Ambiguous" && <>
          <button className="btn primary" disabled={busy || !pick} onClick={() => void act(() => sysApi.hrmApprove(row.hrmEmployeeId, pick))}>Duyệt người này</button>{" "}
          <button className="btn" disabled={busy} onClick={() => void act(() => sysApi.hrmReject(row.hrmEmployeeId))}>Từ chối</button>
        </>}
        {row.status === "Approved" && <button className="btn" disabled={busy} onClick={() => void act(() => sysApi.hrmReject(row.hrmEmployeeId))}>Hủy liên kết</button>}
        {error && <div className="account-bad">{error}</div>}
      </td>
    </tr>
  );
}

export function SysHrmLinksPage() {
  const res = useAsync(sysApi.hrmLinks, []);
  const [tab, setTab] = useState<"all" | HrmLinkStatus>("Proposed");

  if (res.loading) return <LoadingState label="Đang tải từ ETEK Backend…" />;
  if (res.error) return <ErrorState message={res.error.message} onRetry={res.reload} />;
  const { summary: s, items } = res.data!;
  const shown = tab === "all" ? items : items.filter((i) => i.status === tab);
  const donut = ORDER.map((k) => ({ key: STATUS[k].label, count: s[k.toLowerCase() as keyof typeof s] as number })).filter((d) => d.count > 0);

  return (
    <>
      <PageHeader title="Ánh xạ nhân viên HRM ↔ SYS" description="Chỉ lưu trong ETEK Deployment Management; không ghi gì vào SYS hay HRM. Nối theo họ tên đã chuẩn hóa, chỉ đề xuất khi khớp đúng một người mỗi bên; bạn duyệt thì mới có hiệu lực." />
      <div className="kpi-row">
        <KpiCard label="Tổng nhân viên HRM" value={s.total} />
        <KpiCard label="Chờ duyệt" value={s.proposed} tone={s.proposed ? "amber" : undefined} />
        <KpiCard label="Trùng tên, cần chọn" value={s.ambiguous} tone={s.ambiguous ? "blue" : undefined} />
        <KpiCard label="Đã duyệt" value={s.approved} tone="green" />
        <KpiCard label="Chưa nối" value={s.unmatched} />
        <KpiCard label="Đã từ chối" value={s.rejected} />
      </div>
      <HrmTokenCard />
      <TaskImportCard />
      <div className="grid-2">
        <CodeDonut title="Trạng thái ánh xạ" subtitle="Theo số nhân viên HRM đã nhập" data={donut} />
        <ImportCard onDone={res.reload} />
      </div>
      <Card title="Danh sách ánh xạ">
        <Tabs value={tab} onChange={setTab} tabs={[
          ...ORDER.map((k) => ({ id: k as "all" | HrmLinkStatus, label: STATUS[k].label, count: s[k.toLowerCase() as keyof typeof s] as number })),
          { id: "all" as const, label: "Tất cả", count: s.total },
        ]} />
        {shown.length === 0
          ? <EmptyState title={items.length === 0 ? "Chưa có nhân viên HRM nào" : "Không có dòng nào ở mục này"} hint={items.length === 0 ? "Nhập danh sách nhân viên HRM ở khung bên trên để đối chiếu với SYS." : undefined} />
          : <div className="table-wrap"><table className="table">
              <thead><tr><th>ID HRM</th><th>Họ tên HRM</th><th>Trạng thái</th><th>Nhân viên SYS</th><th>Người duyệt</th><th></th></tr></thead>
              <tbody>{shown.map((r) => <Row key={r.hrmEmployeeId + r.status + (r.sysEmployeeId ?? "")} row={r} onChanged={res.reload} />)}</tbody>
            </table></div>}
      </Card>
    </>
  );
}
