import { useEffect, useState, type ReactNode } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { Pagination } from "../../shared/components/DataTable";
import { Badge, Card, EmptyState, ErrorState, KpiCard, LoadingState, PageHeader, ProgressBar, Tabs } from "../../shared/components/ui";
import { FilterBar, SearchInput } from "../../shared/components/filters";
import {
  ApiError, DATASET_LABEL, instantVn, sysApi, sysDate, useAsync,
  type AssigneeItem, type EmployeeItem, type Paged, type PlanItem, type PlanItemRow, type ProjectItem, type RequirementItem, type SolutionItem, type SummaryBucket, type SyncRun, type ProjectMembers } from "./sysApi";
import { lastSync, useSource } from "./SysShell";
import { SummaryCharts, EmployeeTimelineChart } from "./SysCharts";
import { AssigneesStats, EmployeeDetailStats, EmployeesStats, ProjectDetailStats, ProjectsStats, RelatedStats, RequirementDetailStats, RequirementsStats, SolutionDetailStats, SolutionsStats, SyncStats, TasksStats } from "./SysStats";
import { ITEM_STATES, ITEM_STATE_ORDER, PROJECT_STATES, PROJECT_STATE_ORDER, StateBadge } from "./SysStatus";

const PAGE_SIZE = 25;
const RAW_HINT = "Giá trị thô từ SYS; ý nghĩa chưa được xác minh nên ETEK không diễn giải.";

function Raw({ v }: { v: string | null }) {
  return v == null || v === "" ? <>—</> : <Badge tone="gray"><span title={RAW_HINT}>{v}</span></Badge>;
}
const txt = (v: string | null) => v || "—";

function Problem({ error, retry }: { error: ApiError; retry: () => void }) {
  const hint = error.status === 401 ? " Backend từ chối đọc dữ liệu vì chưa cấu hình xác thực (Access__AllowAnonymousRead chỉ dành cho dev cục bộ)." : "";
  return <ErrorState message={error.message + hint} onRetry={retry} />;
}

/** Empty state that tells the truth about why there is nothing, instead of showing sample data. */
function EmptyMirror({ searching }: { searching: boolean }) {
  const { data } = useSource();
  if (searching) return <EmptyState title="Không có bản ghi phù hợp" hint="Thử từ khóa khác." />;
  if (data && !data.enabled) return <EmptyState title="Tích hợp SYS đang tắt" hint="SysIntegration__Enabled=false. Chưa có dữ liệu SYS nào được đồng bộ." />;
  if (data && !data.configured) return <EmptyState title="Chưa cấu hình kết nối SYS" hint={`Thiếu: ${data.missingSettings.join(", ")}`} />;
  return <EmptyState title="Chưa có dữ liệu SYS được đồng bộ" hint="Chạy đồng bộ (worker hoặc POST /api/sync/run) rồi tải lại." />;
}

function Freshness({ dataset }: { dataset: string }) {
  const { data } = useSource();
  const d = data?.datasets.find((x) => x.dataset === dataset);
  if (!d) return null;
  const bad = d.lastRun && d.lastRun.status !== "Succeeded";
  return (
    <p className={`freshness ${bad ? "warn" : ""}`}>
      Nguồn: SYS · {DATASET_LABEL[dataset]} · {d.recordCount} bản ghi trong CSDL ETEK · đồng bộ thành công gần nhất: {instantVn(d.lastSuccessAt)}
      {bad && d.lastRun && <> · <b>lần chạy gần nhất: {d.lastRun.status}{d.lastRun.errorCode ? ` (${d.lastRun.errorCode})` : ""}</b> – dữ liệu hiển thị là bản đồng bộ tốt gần nhất, có thể đã cũ.</>}
    </p>
  );
}

// ---------- generic server-paged list ----------
interface Col<T> { key: string; header: string; render: (r: T) => ReactNode; sort?: string }

function usePagedParams() {
  const [sp, setSp] = useSearchParams();
  const page = Math.max(1, Number(sp.get("page")) || 1);
  const q = sp.get("q") ?? "";
  const [text, setText] = useState(q);
  useEffect(() => {
    if (text === q) return;
    const t = setTimeout(() => setSp((p) => { const n = new URLSearchParams(p); text ? n.set("q", text) : n.delete("q"); n.delete("page"); return n; }, { replace: true }), 300);
    return () => clearTimeout(t);
  }, [text, q, setSp]);
  const setPage = (p: number) => setSp((s) => { const n = new URLSearchParams(s); n.set("page", String(p)); return n; });
  const status = sp.get("status") ?? "";
  const assignee = sp.get("assignee") ?? "";
  const clearAssignee = () => setSp((s) => { const n = new URLSearchParams(s); n.delete("assignee"); n.delete("page"); return n; });
  const state = sp.get("state") ?? "";
  const setState = (v: string) => setSp((s) => { const n = new URLSearchParams(s); v ? n.set("state", v) : n.delete("state"); n.delete("page"); return n; });
  const clearStatus = () => setSp((s) => { const n = new URLSearchParams(s); n.delete("status"); n.delete("page"); return n; });
  const sort = sp.get("sort") ?? "";
  const dir = sp.get("dir") === "desc" ? "desc" : "asc";
  const toggleSort = (key: string) => setSp((s) => {
    const n = new URLSearchParams(s);
    n.set("sort", key); n.set("dir", sort === key && dir === "asc" ? "desc" : "asc"); n.delete("page");
    return n;
  });
  return { page, q, text, setText, setPage, sort, dir, toggleSort, status, clearStatus, state, setState, assignee, clearAssignee };
}

export function PagedList<T>({ dataset, title, description, load, cols, rowKey, onRow, placeholder, extra, stateTabs, defaultState, notice, stats }: {
  dataset: string; title: string; description: string; placeholder: string;
  load: (p: { q: string; page: number; sort: string; dir: string; status: string; state: string; assignee: string }) => Promise<Paged<T>>;
  cols: Col<T>[]; rowKey: (r: T) => string; onRow?: (r: T) => void; extra?: ReactNode;
  stateTabs?: { id: string; label: string; count?: number }[]; defaultState?: string; notice?: ReactNode; stats?: ReactNode;
}) {
  const { page, q, text, setText, setPage, sort, dir, toggleSort, status, clearStatus, state: urlState, setState, assignee, clearAssignee } = usePagedParams();
  const state = urlState || defaultState || "";
  const res = useAsync(() => load({ q, page, sort, dir, status, state, assignee }), [q, page, sort, dir, status, state, assignee]);
  return (
    <>
      <PageHeader title={title} description={description} />
      {stats}
      <Freshness dataset={dataset} />
      {notice}
      {stateTabs && <Tabs tabs={stateTabs} value={state} onChange={setState} />}
      <FilterBar><SearchInput value={text} onChange={setText} placeholder={placeholder} />{status && <button className="btn sm" onClick={clearStatus} title="Bỏ lọc">Status (thô) = {status} ✕</button>}{assignee && <button className="btn sm" onClick={clearAssignee} title="Bỏ lọc">Tài khoản phụ trách (ID {assignee.slice(0, 8)}…) ✕</button>}{extra}</FilterBar>
      <div className="card flush">
        {res.loading ? <LoadingState label="Đang tải từ ETEK Backend…" />
          : res.error ? <Problem error={res.error} retry={res.reload} />
          : res.data!.total === 0 ? <EmptyMirror searching={!!q} />
          : (
            <div className="table-wrap">
              <div className="table-scroll">
                <table className="table">
                  <thead><tr><th className="stt">STT</th>{cols.map((c) => (
                    <th key={c.key} className={c.sort ? "sortable" : ""} onClick={() => c.sort && toggleSort(c.sort)} aria-sort={c.sort && sort === c.sort ? (dir === "asc" ? "ascending" : "descending") : "none"}>
                      {c.header}{c.sort && <span className={"sort " + (sort === c.sort ? "on" : "")}>{sort === c.sort ? (dir === "asc" ? "▲" : "▼") : "↕"}</span>}
                    </th>))}</tr></thead>
                  <tbody>{res.data!.items.map((r, idx) => (
                    <tr key={rowKey(r)} className={onRow ? "click" : ""} onClick={() => onRow?.(r)}><td className="stt">{(res.data!.page - 1) * res.data!.pageSize + idx + 1}</td>{cols.map((c) => <td key={c.key}>{c.render(r)}</td>)}</tr>
                  ))}</tbody>
                </table>
              </div>
              <Pagination page={res.data!.page} pageCount={Math.max(1, Math.ceil(res.data!.total / res.data!.pageSize))} total={res.data!.total} pageSize={res.data!.pageSize} onPage={setPage} />
            </div>
          )}
      </div>
    </>
  );
}

// ---------- pages ----------
export function SysProjectsPage() {
  const nav = useNavigate();
  const sum = useAsync(sysApi.summary, []);
  const tabs = stateTabs(PROJECT_STATE_ORDER, sum.data?.projectsByState, sum.data?.projects);
  const cols: Col<ProjectItem>[] = [
    { key: "code", sort: "code", header: "Mã", render: (p) => <Link className="ent-link" to={"/projects/" + encodeURIComponent(p.id)} onClick={(e) => e.stopPropagation()}>{txt(p.code)}</Link> },
    { key: "name", sort: "name", header: "Tên dự án", render: (p) => <span className="cell-wrap">{txt(p.name)}</span> },
    { key: "state", sort: "state", header: "Tình trạng (suy ra)", render: (p) => <StateBadge kind="project" state={p.plan.state} /> },
    { key: "plan", sort: "overdue", header: "Kế hoạch: xong / tổng · quá hạn", render: (p) => p.plan.total === 0 ? "—" : <span title={`Xong ${p.plan.done} · đang làm ${p.plan.inProgress} · chưa bắt đầu ${p.plan.notStarted} · quá hạn ${p.plan.overdue} · không tính ${p.plan.excluded}`}>{p.plan.done}/{p.plan.total}{p.plan.overdue > 0 && <b className="late"> · {p.plan.overdue} quá hạn</b>}</span> },
    { key: "cust", sort: "customer", header: "Khách hàng", render: (p) => txt(p.customerName) },
    { key: "mgr", sort: "manager", header: "Người phụ trách (TenNguoiPhutrach)", render: (p) => txt(p.managerName) },
    { key: "qlda", header: "QLDA (NguoiPhuTrachQLDA)", render: (p) => txt(p.qldaName) },
    { key: "group", header: "Nhóm thực hiện", render: (p) => txt(p.employeeGroupName ?? null) },
    { key: "from", sort: "dateFrom", header: "DateFrom", render: (p) => sysDate(p.dateFrom) },
    { key: "to", sort: "dateTo", header: "DateTo", render: (p) => sysDate(p.dateTo) },
    { key: "kick", sort: "kickOff", header: "KickOffDate", render: (p) => sysDate(p.kickOffDate) },
    { key: "status", sort: "status", header: "Status (thô)", render: (p) => <Raw v={p.statusRaw} /> },
    { key: "real", sort: "statusReality", header: "StatusReality (thô)", render: (p) => <Raw v={p.statusRealityRaw} /> },
    { key: "prio", header: "Priority (thô)", render: (p) => <Raw v={p.priorityRaw} /> },
  ];
  return <PagedList dataset="project" title="Dự án (SYS)" placeholder="Tìm mã / tên / khách hàng"
    description="Cột Tình trạng được suy ra từ các mục kế hoạch của dự án (trễ / đang thực hiện / hoàn thành…). Status/StatusReality/Priority là mã thô của SYS, ý nghĩa chưa xác minh nên chỉ hiển thị nguyên giá trị."
    load={(p) => sysApi.projects({ ...p, pageSize: PAGE_SIZE })} cols={cols} rowKey={(p) => p.id} stateTabs={tabs} stats={<ProjectsStats />}
    onRow={(p) => nav("/projects/" + encodeURIComponent(p.id))} />;
}

export function SysSolutionsPage() {
  const sum = useAsync(sysApi.summary, []);
  const tabs = stateTabs(ITEM_STATE_ORDER, sum.data?.solutionsByState, sum.data?.solutions);
  const cols: Col<SolutionItem>[] = [
    { key: "code", sort: "code", header: "Mã", render: (s) => txt(s.code) },
    { key: "name", sort: "name", header: "Tên giải pháp", render: (s) => <Link className="ent-link cell-wrap" to={"/solutions/" + encodeURIComponent(s.id)}>{txt(s.name)}</Link> },
    { key: "state", sort: "state", header: "Tình trạng (suy ra)", render: (s) => <StateBadge kind="item" state={s.state} days={s.daysOverdue} /> },
    { key: "cust", sort: "customer", header: "Khách hàng", render: (s) => txt(s.customerName) },
    { key: "recv", sort: "receiver", header: "Người nhận", render: (s) => txt(s.receiverName) },
    { key: "proj", header: "Dự án liên kết", render: (s) => s.projects.length === 0 ? "—" : <>{s.projects.map((p, i) => p.projectId ? <span key={i}>{i > 0 && ", "}<Link className="ent-link" to={"/projects/" + encodeURIComponent(p.projectId)}>{p.projectCode ?? p.projectId}</Link></span> : null)}</> },
    { key: "yc", header: "Yêu cầu KH", render: (s) => txt(s.customerRequirementCode) },
    { key: "ps", sort: "planStart", header: "PlanStartDate", render: (s) => sysDate(s.planStartDate) },
    { key: "pd", sort: "planDue", header: "PlanDueDate", render: (s) => sysDate(s.planDueDate) },
    { key: "ad", sort: "actualDue", header: "ActualDueDate", render: (s) => sysDate(s.actualDueDate) },
    { key: "status", sort: "status", header: "Status (thô)", render: (s) => <Raw v={s.statusRaw} /> },
    { key: "late", header: "StatusLate (thô)", render: (s) => <Raw v={s.statusLateRaw} /> },
  ];
  return <PagedList dataset="solution" title="Giải pháp (SYS)" placeholder="Tìm mã / tên / khách hàng"
    description="Tình trạng suy ra từ PlanDueDate và ActualDueDate của SYS. Liên kết dự án lấy từ ListProjectSolution (trường ProjectId trống trong dữ liệu thật); giải pháp chưa gắn dự án hiển thị —. Status là mã thô."
    load={(p) => sysApi.solutions({ ...p, pageSize: PAGE_SIZE })} cols={cols} rowKey={(s) => s.id} stateTabs={tabs} stats={<SolutionsStats />} />;
}

export function SysRequirementsPage() {
  const cols: Col<RequirementItem>[] = [
    { key: "code", sort: "code", header: "Mã", render: (r) => txt(r.code) },
    { key: "name", sort: "name", header: "Tên yêu cầu", render: (r) => <Link className="ent-link cell-wrap" to={"/requirements/" + encodeURIComponent(r.id)}>{txt(r.name)}</Link> },
    { key: "cust", sort: "customer", header: "Khách hàng", render: (r) => txt(r.customerName) },
    { key: "recv", sort: "receiver", header: "Người nhận", render: (r) => txt(r.receiverName) },
    { key: "rec", header: "ReceiptDate", render: (r) => sysDate(r.receiptDate) },
    { key: "bg", sort: "ngayKHCanBG", header: "NgayKHCanBG", render: (r) => sysDate(r.ngayKHCanBG) },
    { key: "pf", sort: "planFinish", header: "PlanFinishDate", render: (r) => sysDate(r.planFinishDate) },
    { key: "n", header: "Số giải pháp", render: (r) => r.solutionCount },
    { key: "status", sort: "status", header: "Status (thô)", render: (r) => <Raw v={r.statusRaw} /> },
  ];
  return <PagedList dataset="customer_requirement" title="Yêu cầu khách hàng (SYS)" placeholder="Tìm mã / tên / khách hàng"
    description="Danh sách yêu cầu khách hàng đã đồng bộ từ SYS."
    load={(p) => sysApi.requirements({ ...p, pageSize: PAGE_SIZE })} cols={cols} rowKey={(r) => r.id} stats={<RequirementsStats />} />;
}

function NotFound({ what, back, to }: { what: string; back: string; to: string }) {
  return <><EmptyState title={"Không tìm thấy " + what + " trong CSDL ETEK"} hint="Chưa được đồng bộ hoặc ID không đúng." /><Link className="btn" to={to}>{back}</Link></>;
}

export function SysSolutionDetailPage() {
  const { id = "" } = useParams();
  const res = useAsync(() => sysApi.solution(id), [id]);
  if (res.loading) return <LoadingState label="Đang tải từ ETEK Backend…" />;
  if (res.error) return res.error.status === 404 ? <NotFound what="giải pháp" back="Về danh sách" to="/solutions" /> : <Problem error={res.error} retry={res.reload} />;
  const s = res.data!;
  return (
    <>
      <PageHeader title={s.name ?? s.code ?? s.id} description={"Giải pháp SYS · " + (s.code ?? "—")} actions={<Link className="btn" to="/solutions">← Danh sách</Link>} />
      <SolutionDetailStats s={s} />
      <div className="grid-2">
        <Card title="Thông tin (thô từ SYS)">
          <dl className="dl">
            <dt>SYS Id</dt><dd><code>{s.id}</code></dd>
            <dt>Mã</dt><dd>{txt(s.code)}</dd>
            <dt>Khách hàng</dt><dd>{txt(s.customerName)}</dd>
            <dt>Người nhận</dt><dd>{s.receiverId ? <Link className="ent-link" to={"/employees/" + encodeURIComponent(s.receiverId)}>{txt(s.receiverName)}</Link> : txt(s.receiverName)}</dd>
            <dt>Tình trạng (suy ra)</dt><dd><StateBadge kind="item" state={s.state} days={s.daysOverdue} /></dd>
            <dt>PlanStartDate</dt><dd>{sysDate(s.planStartDate)}</dd>
            <dt>PlanDueDate</dt><dd>{sysDate(s.planDueDate)}</dd>
            <dt>PlanFinishDate</dt><dd>{sysDate(s.planFinishDate)}</dd>
            <dt>ActualStartDate</dt><dd>{sysDate(s.actualStartDate)}</dd>
            <dt>ActualDueDate</dt><dd>{sysDate(s.actualDueDate)}</dd>
            <dt>Status (thô)</dt><dd><Raw v={s.statusRaw} /></dd>
            <dt>StatusLate (thô)</dt><dd><Raw v={s.statusLateRaw} /></dd>
            <dt>Yêu cầu khách hàng</dt><dd>{s.customerRequirementId ? <Link className="ent-link" to={"/requirements/" + encodeURIComponent(s.customerRequirementId)}>{txt(s.customerRequirementCode)}</Link> : txt(s.customerRequirementCode)}</dd>
            <dt>Đồng bộ lúc</dt><dd>{instantVn(s.lastSyncedAt)}</dd>
          </dl>
        </Card>
        <Card title="Mô tả & phân loại (thô từ SYS)">
          {s.extra ? (
            <dl className="dl">
              <dt>Mô tả</dt><dd className="cell-wrap">{txt(s.extra.description)}</dd>
              <dt>Người đề nghị</dt><dd>{txt(s.extra.petitionerName)}</dd>
              <dt>Khách hàng cuối</dt><dd>{txt(s.extra.endCustomerName)}</dd>
              <dt>Lĩnh vực</dt><dd>{txt(s.extra.businessDomain)}</dd>
              <dt>Nhóm giải pháp</dt><dd>{txt(s.extra.solutionGroupName)}</dd>
              <dt>Nhóm bán hàng</dt><dd>{txt(s.extra.saleGroupName)}</dd>
              <dt>Khối (SBU)</dt><dd>{txt(s.extra.sbuName)}</dd>
              <dt>Phòng làm giải pháp</dt><dd>{txt(s.extra.departmentName)}</dd>
              <dt>Phòng kinh doanh</dt><dd>{txt(s.extra.salesDepartmentName)}</dd>
              <dt>StartDate</dt><dd>{sysDate(s.extra.startDate)}</dd>
              <dt>FinishDate</dt><dd>{sysDate(s.extra.finishDate)}</dd>
              <dt>TrangThaiDuyetDuToan (thô)</dt><dd><Raw v={s.extra.estimateApprovalRaw} /></dd>
              <dt>ApproveDocument (thô)</dt><dd><Raw v={s.extra.approveDocumentRaw} /></dd>
            </dl>
          ) : <EmptyState title="Không có thông tin bổ sung" />}
        </Card>
        <Card title="Dự án liên kết" subtitle="Theo ListProjectSolution">
          {s.projects.length === 0 ? <EmptyState title="Chưa gắn dự án nào" /> : <ul className="plain-list">{s.projects.map((p, i) => <li key={i}>{p.projectId ? <Link className="ent-link" to={"/projects/" + encodeURIComponent(p.projectId)}>{txt(p.projectCode ?? p.projectId)}</Link> : txt(p.projectCode)} {txt(p.projectName)}</li>)}</ul>}
        </Card>
      </div>
    </>
  );
}

export function SysRequirementDetailPage() {
  const { id = "" } = useParams();
  const res = useAsync(() => sysApi.requirement(id), [id]);
  if (res.loading) return <LoadingState label="Đang tải từ ETEK Backend…" />;
  if (res.error) return res.error.status === 404 ? <NotFound what="yêu cầu khách hàng" back="Về danh sách" to="/requirements" /> : <Problem error={res.error} retry={res.reload} />;
  const { requirement: r, solutions } = res.data!;
  return (
    <>
      <PageHeader title={r.name ?? r.code ?? r.id} description={"Yêu cầu khách hàng SYS · " + (r.code ?? "—")} actions={<Link className="btn" to="/requirements">← Danh sách</Link>} />
      <RequirementDetailStats solutions={solutions} />
      <div className="grid-2">
        <Card title="Thông tin (thô từ SYS)">
          <dl className="dl">
            <dt>SYS Id</dt><dd><code>{r.id}</code></dd>
            <dt>Mã</dt><dd>{txt(r.code)}</dd>
            <dt>Khách hàng</dt><dd>{txt(r.customerName)}</dd>
            <dt>Người nhận</dt><dd>{r.receiverId ? <Link className="ent-link" to={"/employees/" + encodeURIComponent(r.receiverId)}>{txt(r.receiverName)}</Link> : txt(r.receiverName)}</dd>
            <dt>ReceiptDate</dt><dd>{sysDate(r.receiptDate)}</dd>
            <dt>NgayKHCanBG</dt><dd>{sysDate(r.ngayKHCanBG)}</dd>
            <dt>PlanFinishDate</dt><dd>{sysDate(r.planFinishDate)}</dd>
            <dt>Status (thô)</dt><dd><Raw v={r.statusRaw} /></dd>
            <dt>Đồng bộ lúc</dt><dd>{instantVn(r.lastSyncedAt)}</dd>
          </dl>
        </Card>
        <Card title="Giải pháp thuộc yêu cầu" subtitle={"Liên kết bằng CustomerRequirementId · " + solutions.length + (r.solutionCount !== solutions.length ? " (SYS ghi " + r.solutionCount + ")" : "")}>
          {solutions.length === 0 ? <EmptyState title="Chưa có giải pháp đồng bộ tham chiếu yêu cầu này" /> : <ul className="plain-list">{solutions.map((s) => <li key={s.id}><Link className="ent-link" to={"/solutions/" + encodeURIComponent(s.id)}>{txt(s.code)}</Link> {txt(s.name)} <StateBadge kind="item" state={s.state} days={s.daysOverdue} /></li>)}</ul>}
        </Card>
      </div>
    </>
  );
}

export function SysProjectDetailPage() {
  const { id = "" } = useParams();
  const project = useAsync(() => sysApi.project(id), [id]);
  const plan = useAsync(() => sysApi.projectPlan(id), [id]);
  const sols = useAsync(() => sysApi.solutions({ projectId: id, pageSize: 200 }), [id]);
  const members = useAsync(() => sysApi.projectMembers(id), [id]);

  if (project.loading) return <LoadingState label="Đang tải từ ETEK Backend…" />;
  if (project.error) return project.error.status === 404
    ? <><EmptyState title="Không tìm thấy dự án trong CSDL ETEK" hint="Dự án chưa được đồng bộ hoặc ID không đúng." /><Link className="btn" to="/projects">Về danh sách</Link></>
    : <Problem error={project.error} retry={project.reload} />;
  const p = project.data!;
  return (
    <>
      <PageHeader title={p.name ?? p.code ?? p.id} description={`Dự án SYS · ${p.code ?? "—"} · đồng bộ lúc ${instantVn(p.lastSyncedAt)}`} actions={<Link className="btn" to="/projects">← Danh sách</Link>} />
      <ProjectDetailStats plan={p.plan} solutionTotal={sols.data?.total ?? null} items={plan.data?.items ?? null} />
      <div className="grid-2">
        <Card title="Thông tin (thô từ SYS)">
          <dl className="dl">
            <dt>SYS Id</dt><dd><code>{p.id}</code></dd>
            <dt>Khách hàng</dt><dd>{txt(p.customerName)}</dd>
            <dt>Phòng</dt><dd>{txt(p.departmentName)}</dd>
            <dt>QLDA (quản lý dự án)</dt><dd>{txt(p.qldaName)} <small className="muted">(ManageId <code>{p.manageId ?? "—"}</code>)</small></dd>
            <dt>Người phụ trách (TenNguoiPhutrach)</dt><dd>{txt(p.managerName)}</dd>
            <dt>Nhóm thực hiện</dt><dd>{txt(p.employeeGroupName ?? null)}</dd>
            <dt>DateFrom</dt><dd>{sysDate(p.dateFrom)}</dd>
            <dt>DateTo</dt><dd>{sysDate(p.dateTo)}</dd>
            <dt>KickOffDate</dt><dd>{sysDate(p.kickOffDate)}</dd>
            <dt>Status</dt><dd><Raw v={p.statusRaw} /></dd>
            <dt>StatusReality</dt><dd><Raw v={p.statusRealityRaw} /></dd>
            <dt>Priority</dt><dd><Raw v={p.priorityRaw} /></dd>
            <dt>Tình trạng (suy ra)</dt><dd><StateBadge kind="project" state={p.plan.state} /> <small className="muted">xong {p.plan.done}/{p.plan.total} · quá hạn {p.plan.overdue}</small></dd>
          </dl>
        </Card>
        <Card title="Thành viên tham gia" subtitle={members.data && Array.isArray(members.data.members) ? memberSubtitle(members.data) : undefined}>
          {members.loading ? <LoadingState label="Đang tải…" /> : members.error ? <Problem error={members.error} retry={members.reload} />
            : !Array.isArray(members.data?.members) || members.data.members.length === 0 ? <EmptyState title="SYS chưa cho biết người tham gia dự án này" />
            : <ul className="plain-list">{members.data!.members.map((m) => <li key={m.employeeId}><Link className="ent-link" to={"/employees/" + encodeURIComponent(m.employeeId)}>{m.name ?? "(chưa có tên)"}</Link>{m.code && <small className="muted"> {m.code}</small>} <Badge tone="blue">{m.role}</Badge>{(m.from || m.to) && <small className="muted"> · {sysDate(m.from)} – {sysDate(m.to)}</small>}{!m.inRoster && <> <Badge tone="gray">ngoài danh sách phòng</Badge></>}</li>)}</ul>}
        </Card>
        <Card title="Giải pháp thuộc dự án" subtitle="Liên kết bằng SYS ProjectId">
          {sols.loading ? <LoadingState label="Đang tải…" /> : sols.error ? <Problem error={sols.error} retry={sols.reload} />
            : sols.data!.total === 0 ? <EmptyState title="Chưa có giải pháp được đồng bộ cho dự án này" />
            : <ul className="plain-list">{sols.data!.items.map((s) => <li key={s.id}><Link className="ent-link" to={"/solutions/" + encodeURIComponent(s.id)}>{txt(s.code)}</Link> {txt(s.name)} <StateBadge kind="item" state={s.state} days={s.daysOverdue} /></li>)}
              {sols.data!.total > sols.data!.items.length && <li className="muted">… và {sols.data!.total - sols.data!.items.length} giải pháp khác</li>}</ul>}
        </Card>
      </div>
      <Card title="Kế hoạch dự án (GetListPlanByProjectId)" className="flush-card"
        subtitle={plan.data ? `Đồng bộ lúc ${instantVn(plan.data.lastSyncedAt)}` : undefined}>
        {plan.loading ? <LoadingState label="Đang tải…" /> : plan.error ? (plan.error.status === 404
          ? <EmptyState title="Chưa đồng bộ kế hoạch cho dự án này" hint="Dataset project_plan chưa chạy hoặc dự án chưa có kế hoạch." />
          : <Problem error={plan.error} retry={plan.reload} />)
          : plan.data!.items.length === 0 ? <EmptyState title="SYS không trả về mục kế hoạch nào" />
          : (
            <PlanTree items={plan.data!.items} />
          )}
      </Card>
    </>
  );
}

/** Count = people SYS lists on the project (ProjectEmployee), the same list the department reports on; the group is context only. */
function memberSubtitle(m: ProjectMembers) {
  const listed = m.sysListed ?? 0, extra = m.members.length - listed;
  return listed + " người theo danh sách nhân sự dự án (SYS)" + (extra > 0 ? " · + QLDA không có trong danh sách" : "") + (m.groupName ? " · Nhóm thực hiện: " + m.groupName : "");
}

// ---------- plan hierarchy (parent / child) with expand & collapse ----------
const planLabel = (it: PlanItem) => it.planName || it.stageName || it.contractName || it.phaseName || null;

export function PlanTree({ items }: { items: PlanItem[] }) {
  const [collapsed, setCollapsed] = useState<Set<string>>(new Set());
  // items arrive depth-first from the backend; a row is visible when none of its ancestors is collapsed
  const parentOf = new Map(items.filter((i) => i.id).map((i) => [i.id!, i.parentId]));
  const hidden = (it: PlanItem) => {
    let cur = it.parentId; const guard = new Set<string>();
    while (cur && !guard.has(cur)) { if (collapsed.has(cur)) return true; guard.add(cur); cur = parentOf.get(cur) ?? null; }
    return false;
  };
  const parents = items.filter((i) => i.id && (i.childCount ?? 0) > 0).map((i) => i.id!);
  const toggle = (id: string) => setCollapsed((s) => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  const rows = items.filter((it) => !hidden(it));
  return (
    <>
      <div className="tree-bar">
        <button className="btn sm" onClick={() => setCollapsed(new Set())} disabled={collapsed.size === 0}>Mở rộng tất cả</button>
        <button className="btn sm" onClick={() => setCollapsed(new Set(parents))} disabled={parents.length === 0 || collapsed.size === parents.length}>Thu gọn tất cả</button>
        <span className="muted">Hiển thị {rows.length}/{items.length} mục</span>
      </div>
      <div className="table-scroll"><table className="table">
        <thead><tr><th>STT</th><th>Kế hoạch</th><th>Giai đoạn</th><th>Hợp đồng</th><th>Phase</th><th>Người phụ trách</th><th>DoneRatio (thô)</th><th>PlanStartDate</th><th>PlanDueDate</th><th>Status (thô)</th><th>Tình trạng (suy ra)</th><th>InternalStatus (thô)</th></tr></thead>
        <tbody>{rows.map((it, i) => {
          const kids = it.childCount ?? 0; const open = !!it.id && !collapsed.has(it.id);
          return (
            <tr key={it.id ?? i} className={kids > 0 ? "tree-parent" : ""}>
              <td className="stt">{it.outline ?? i + 1}</td>
              <td style={{ paddingLeft: 8 + (it.depth ?? 0) * 20 }}><span className="cell-wrap">
                {kids > 0
                  ? <button className="tree-toggle" aria-expanded={open} aria-label={(open ? "Thu gọn " : "Mở rộng ") + (planLabel(it) ?? it.outline ?? "")} onClick={() => it.id && toggle(it.id)}>{open ? "▾" : "▸"}</button>
                  : <span className="tree-toggle spacer" />}
                {planLabel(it) ?? (it.parentName ? <i title="Mục không có tên; hiển thị tên mục cha">↳ {it.parentName}</i> : "(không có tên)")}
                {kids > 0 && <small className="muted"> ({kids})</small>}
              </span></td>
              <td>{txt(it.stageName)}</td><td>{txt(it.contractName)}</td><td>{txt(it.phaseName)}</td><td>{txt(it.responsiblePersonName)}</td>
              <td><Raw v={it.doneRatioRaw} /></td><td>{sysDate(it.planStartDate)}</td><td>{sysDate(it.planDueDate)}</td><td><Raw v={it.statusRaw} /></td>
              <td><StateBadge kind="item" state={it.state} days={it.daysOverdue} /></td><td><Raw v={it.internalStatusRaw} /></td>
            </tr>
          );
        })}</tbody>
      </table></div>
    </>
  );
}

// ---------- overview / sync status ----------
function runTone(s: string) { return s === "Succeeded" ? "green" : s === "Partial" ? "amber" : s === "Failed" ? "red" : "gray"; }

function RunsTable({ runs }: { runs: SyncRun[] }) {
  if (runs.length === 0) return <EmptyState title="Chưa có lần đồng bộ nào" />;
  return (
    <div className="table-scroll"><table className="table">
      <thead><tr><th>Bắt đầu (giờ VN)</th><th>Dataset</th><th>Kích hoạt</th><th>Kết quả</th><th>Trang</th><th>Nhận</th><th>Mới</th><th>Đổi</th><th>Giữ nguyên</th><th>Bỏ qua (no id)</th><th>Lỗi</th></tr></thead>
      <tbody>{runs.map((r, i) => (
        <tr key={i}><td>{instantVn(r.startedAt)}</td><td>{DATASET_LABEL[r.dataset] ?? r.dataset}</td><td>{r.trigger}</td>
          <td><Badge tone={runTone(r.status)}>{r.status}</Badge></td><td>{r.pages}</td><td>{r.fetched}</td><td>{r.inserted}</td><td>{r.updated}</td><td>{r.unchanged}</td><td>{r.skippedNoId}</td>
          <td><span className="cell-wrap">{r.errorCode ? <><b>{r.errorCode}</b> {r.errorMessage}</> : "—"}</span></td></tr>))}</tbody>
    </table></div>
  );
}

export function SysOverviewPage() {
  const src = useSource();
  if (src.loading) return <LoadingState label="Đang kiểm tra nguồn SYS…" />;
  if (src.error) return <Problem error={src.error} retry={src.reload} />;
  const s = src.data!;
  const total = s.datasets.reduce((n, d) => n + d.recordCount, 0);
  return (
    <>
      <PageHeader title="Tổng quan nguồn SYS" description="Trạng thái kết nối và đồng bộ. Ứng dụng chỉ đọc SYS; không có dữ liệu mẫu ở chế độ này." />
      {!s.enabled && <p className="notice">Tích hợp SYS <b>đang tắt</b> (SysIntegration__Enabled=false).</p>}
      {s.enabled && !s.configured && <p className="notice">Chưa cấu hình đủ để gọi SYS. Thiếu: <b>{s.missingSettings.join(", ")}</b>. Cần credentials mới được cấp (không dùng lại credentials trong workflow n8n cũ).</p>}
      <div className="kpi-row">
        <KpiCard label="Bản ghi SYS đã đồng bộ" value={total} hint="trong CSDL ETEK" />
        <KpiCard label="Đồng bộ thành công gần nhất" value={lastSync(s) ? instantVn(lastSync(s)) : "Chưa có"} />
        <KpiCard label="Kết nối SYS" value={s.enabled ? (s.configured ? "Đã cấu hình" : "Thiếu cấu hình") : "Tắt"} tone={s.enabled && s.configured ? "green" : "amber"} />
      </div>
      <Card title="Dataset" className="flush-card">
        <div className="table-scroll"><table className="table">
          <thead><tr><th>Dataset</th><th>Bản ghi</th><th>Thành công gần nhất</th><th>Lần chạy gần nhất</th></tr></thead>
          <tbody>{s.datasets.map((d) => (
            <tr key={d.dataset}><td>{DATASET_LABEL[d.dataset] ?? d.dataset}</td><td>{d.recordCount}</td><td>{instantVn(d.lastSuccessAt)}</td>
              <td>{d.lastRun ? <><Badge tone={runTone(d.lastRun.status)}>{d.lastRun.status}</Badge> {d.lastRun.errorCode && <small>{d.lastRun.errorCode}</small>}</> : "Chưa chạy"}</td></tr>))}</tbody>
        </table></div>
      </Card>
      <SummaryCharts />
    </>
  );
}

function SysAccountCard({ onSynced }: { onSynced: () => void }) {
  const account = useAsync(sysApi.account, []);
  const [username, setUsername] = useState<string | null>(null);
  const [password, setPassword] = useState("");
  const [adminKey, setAdminKey] = useState("");   // memory only: never stored in the browser
  const [busy, setBusy] = useState<"save" | "sync" | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const user = username ?? account.data?.username ?? "";

  async function run(kind: "save" | "sync", action: () => Promise<{ ok: boolean; text: string }>) {
    setBusy(kind); setMessage(null);
    try { setMessage(await action()); }
    catch (e) { setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) }); }
    finally { setBusy(null); account.reload(); onSynced(); }
  }
  const save = () => run("save", async () => {
    const r = await sysApi.saveAccount(user, password, adminKey);
    if (r.ok) setPassword("");
    return { ok: r.ok, text: r.ok ? "Đã lưu, đăng nhập SYS thành công." : `Đã lưu nhưng SYS không nhận: ${r.error}` };
  });
  const syncNow = () => run("sync", async () => {
    const results = await sysApi.syncNow(adminKey);
    const failed = results.filter((r) => r.status === "Failed" || r.status === "Partial");
    return { ok: failed.length === 0, text: failed.length === 0 ? "Đồng bộ xong." : `Đồng bộ lỗi ${failed.length} nhóm dữ liệu: ${failed[0]!.errorMessage ?? failed[0]!.errorCode}` };
  });

  return (
    <Card title="Tài khoản đồng bộ SYS">
      <form className="account-form" onSubmit={(e) => { e.preventDefault(); void save(); }}>
        <label>Tên đăng nhập SYS<input value={user} onChange={(e) => setUsername(e.target.value)} autoComplete="off" /></label>
        <label>Mật khẩu SYS<input type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" placeholder={account.data?.hasPassword ? "Đã lưu (nhập để đổi)" : ""} /></label>
        <label>Khóa quản trị<input type="password" value={adminKey} onChange={(e) => setAdminKey(e.target.value)} autoComplete="off" /></label>
        <div className="account-actions">
          <button type="submit" className="btn primary" disabled={!!busy || !user || !password || !adminKey}>{busy === "save" ? "Đang kiểm tra…" : "Lưu và kiểm tra"}</button>
          <button type="button" className="btn" disabled={!!busy || !adminKey} onClick={() => void syncNow()}>{busy === "sync" ? "Đang đồng bộ…" : "Đồng bộ ngay"}</button>
        </div>
      </form>
      {message && <p role="status" className={message.ok ? "account-ok" : "account-bad"}>{message.text}</p>}
      {account.data?.rejected && !message && <p className="account-bad">{account.data.rejected}</p>}
      {account.data && !account.data.canSave && <p className="account-bad">Chưa có Admin__ApiKey trên máy chủ nên chưa lưu được.</p>}
      {account.data?.updatedAt && <p className="muted">Lưu lần cuối: {instantVn(account.data.updatedAt)}</p>}
    </Card>
  );
}

export function SysAdminPage() {
  const src = useSource();
  const runs = useAsync(() => sysApi.runs(50), []);
  const reloadAll = () => { src.reload(); runs.reload(); };
  return (
    <>
      <PageHeader title="Đồng bộ & Quản trị" description="Tài khoản SYS và lịch sử đồng bộ." />
      <SyncStats source={src.data ?? null} runs={runs.data ?? null} />
      <SysAccountCard onSynced={reloadAll} />
      <Card title="Lịch sử đồng bộ (50 lần gần nhất)" className="flush-card">
        {runs.loading ? <LoadingState label="Đang tải…" /> : runs.error ? <Problem error={runs.error} retry={runs.reload} /> : <RunsTable runs={runs.data!} />}
      </Card>
    </>
  );
}

// ---------- modules without enough verified contract ----------
const PARTIAL: Record<string, { title: string; why: string[] }> = {
  employees: { title: "Nhân sự", why: [
    "Các endpoint nhân sự/tổ chức (ComboboxCommon…, Employees) mới được quan sát từ HAR; chưa có request contract nên không được gọi.",
    "Danh sách combo không phải headcount chính thức và không chứng minh trạng thái đang làm/nghỉ.",
    "Cơ cấu nhóm và quan hệ quản lý là TBD (D-008) – chưa thể phân quyền Trưởng nhóm theo dữ liệu thật." ] },
  tasks: { title: "Theo dõi công việc", why: [
    "Kế hoạch theo dự án đã đồng bộ (xem chi tiết dự án) nhưng response chưa có ID công việc và ngày kế hoạch đã xác nhận.",
    "/api/Plans/SearchPlans (có Plan/Actual dates, DoneRatio) chưa có request contract nên không được gọi." ] },
  overdue: { title: "Công việc quá hạn", why: [
    "Cần ngày hạn kế hoạch và dấu hiệu hoàn thành đã xác nhận ngữ nghĩa. Công việc đã hoàn thành không bao giờ được tính là quá hạn.",
    "InternalStatus != OK không phải quy tắc quá hạn. Backend đã có bộ tính toán Asia/Ho_Chi_Minh nhưng chưa được áp dụng cho trường SYS nào vì mapping chưa được duyệt." ] },
  workload: { title: "Workload & Work Diary", why: [
    "/api/Plans/SearchWorkingTime, /api/WorkDiary/SearchWorkDiary và SearchWorkingTime chưa có request contract nên không được gọi.",
    "Khi có, giờ kế hoạch, nhật ký và thực tế sẽ được lưu và hiển thị tách biệt; TotalTime không mặc định là actual đã xác thực." ] },
  reports: { title: "Báo cáo", why: ["Phụ thuộc dữ liệu công việc, workload và nhân sự ở trên."] },
  notifications: { title: "Thông báo", why: ["Quy tắc cảnh báo và kênh gửi (D-010) chưa được phê duyệt; cần dữ liệu quá hạn đã xác nhận trước."] },
};

export function SysPartialPage({ module }: { module: keyof typeof PARTIAL }) {
  const m = PARTIAL[module];
  return (
    <>
      <PageHeader title={`${m.title} – chưa có dữ liệu SYS`} description="PARTIAL: màn hình này không hiển thị dữ liệu mẫu ở chế độ SYS." />
      {(module === "workload" || module === "reports" || module === "notifications") && <RelatedStats kpis={module} />}
      <p className="notice">Để tránh số liệu sai, ETEK chỉ hiển thị dữ liệu đã đọc thật từ SYS. Phần này đang chờ bằng chứng/contract:</p>
      <Card><ul className="plain-list">{m.why.map((w) => <li key={w}>{w}</li>)}</ul></Card>
      <p className="muted">Chế độ xem thử bằng dữ liệu mẫu có ở bản demo (<code>VITE_DATA_SOURCE=demo</code>), tách biệt hoàn toàn với dữ liệu SYS.</p>
    </>
  );
}

function stateTabs(order: string[], buckets: SummaryBucket[] | undefined, total: number | undefined) {
  const names = order === PROJECT_STATE_ORDER ? PROJECT_STATES : ITEM_STATES;
  const count = (k: string) => buckets?.find((b) => b.key === k)?.count;
  return [{ id: "", label: "Tất cả", count: total }, ...order.filter((k) => (count(k) ?? 0) > 0 || !buckets).map((k) => ({ id: k, label: names[k].label, count: count(k) }))];
}

/** Plan items across all projects ("tasks"). With defaultState="Overdue" this is the overdue list. */
export function SysTasksPage({ overdueOnly = false }: { overdueOnly?: boolean }) {
  const nav = useNavigate();
  const sum = useAsync(sysApi.summary, []);
  const tabs = stateTabs(ITEM_STATE_ORDER, sum.data?.planItemsByState, sum.data?.planItems);
  const cols: Col<PlanItemRow>[] = [
    { key: "proj", sort: "project", header: "Dự án", render: (r) => <Link className="ent-link" to={"/projects/" + encodeURIComponent(r.projectId)} onClick={(e) => e.stopPropagation()}>{txt(r.projectCode)}</Link> },
    { key: "plan", sort: "plan", header: "Mục kế hoạch", render: (r) => <span className="cell-wrap" style={{ paddingLeft: (r.item.level ?? 0) * 14 }}>{r.item.planName || r.item.stageName || r.item.contractName || r.item.phaseName || (r.item.parentName ? <i title="Mục không có tên; hiển thị tên mục cha">↳ {r.item.parentName}</i> : "(không có tên)")}</span> },
    { key: "outline", header: "STT (trong dự án)", render: (r) => txt(r.item.outline ?? null) },
    { key: "stage", header: "Giai đoạn", render: (r) => txt(r.item.stageName) },
    { key: "who", sort: "responsible", header: "Người phụ trách", render: (r) => <span className="cell-wrap">{txt(r.item.responsiblePersonName)}</span> },
    { key: "done", sort: "done", header: "Tiến độ (DoneRatio)", render: (r) => { const n = Number(r.item.doneRatioRaw); return Number.isFinite(n) ? <ProgressBar value={Math.max(0, Math.min(100, n))} /> : "—"; } },
    { key: "start", sort: "start", header: "PlanStartDate", render: (r) => sysDate(r.item.planStartDate) },
    { key: "due", sort: "due", header: "PlanDueDate", render: (r) => sysDate(r.item.planDueDate) },
    { key: "state", sort: "state", header: "Tình trạng (suy ra)", render: (r) => <StateBadge kind="item" state={r.item.state} days={r.item.daysOverdue} /> },
    { key: "days", sort: "daysOverdue", header: "Số ngày trễ", render: (r) => r.item.state === "Overdue" ? <b className="late">{r.item.daysOverdue}</b> : "—" },
    { key: "status", header: "Status (thô)", render: (r) => <Raw v={r.item.statusRaw} /> },
  ];
  return <PagedList dataset="project_plan" title={overdueOnly ? "Công việc quá hạn (SYS)" : "Theo dõi công việc (SYS)"} placeholder="Tìm kế hoạch / dự án / người phụ trách"
    description={overdueOnly ? "Các mục kế hoạch đã quá PlanDueDate mà chưa đạt 100% — sắp theo hạn cũ nhất trước. Đây là danh sách để cân đối công việc, không phải đánh giá cá nhân." : "Mọi mục kế hoạch của các dự án (GetListPlanByProjectId). Dùng các thẻ để xem việc trễ, đã xong, còn hạn…"}
    load={(p) => sysApi.planItems({ q: p.q, page: p.page, pageSize: PAGE_SIZE, sort: p.sort || "due", dir: p.dir, state: p.state, assigneeId: p.assignee })}
    cols={cols} rowKey={(r) => r.projectId + "|" + (r.item.id ?? "")} onRow={(r) => nav("/projects/" + encodeURIComponent(r.projectId))}
    stateTabs={overdueOnly ? undefined : tabs} defaultState={overdueOnly ? "Overdue" : undefined} stats={<TasksStats overdueOnly={overdueOnly} />} />;
}

// ---------------- people derived from synced data (NOT a roster) ----------------
const SOURCE_LABEL: Record<string, string> = {
  "project.ManageId": "quản lý dự án", "solution.ReceiverId": "nhận giải pháp", "requirement.Reciever": "nhận yêu cầu",
  "group.member": "thành viên nhóm thực hiện", "project.member": "thành viên dự án", "plan.MainUserId": "phụ trách mục KH", "plan.ListIdUserId": "tham gia mục KH", "employee.roster": "danh sách nhân viên phòng",
};

export function SysEmployeesPage() {
  const inRoster = useAsync(() => sysApi.employees({ roster: true, pageSize: 1 }), []);
  const outside = useAsync(() => sysApi.employees({ roster: false, pageSize: 1 }), []);
  const tabs = [
    { id: "roster", label: "Nhân viên phòng", count: inRoster.data?.total },
    { id: "other", label: "Khác (xuất hiện trong dữ liệu)", count: outside.data?.total },
    { id: "all", label: "Tất cả", count: inRoster.data && outside.data ? inRoster.data.total + outside.data.total : undefined },
  ];
  const cols: Col<EmployeeItem>[] = [
    { key: "name", sort: "name", header: "Họ tên", render: (e) => <Link className="ent-link" to={"/employees/" + encodeURIComponent(e.id)}>{e.name ?? "(chưa có tên)"}</Link> },
    { key: "code", header: "Mã NV", render: (e) => txt(e.code) },
    { key: "src", header: "Nhận diện qua", render: (e) => <span className="cell-wrap">{e.sources.map((s) => SOURCE_LABEL[s] ?? s).join(" · ")}</span> },
    { key: "p", header: "Dự án tham gia", render: (e) => e.load.projects ? <span title={`Quản lý ${e.load.projectsManaged ?? 0} · còn lại qua giải pháp được nhận`}>{e.load.projects}</span> : "—" },
    { key: "s", header: "Giải pháp", render: (e) => e.load.solutions || "—" },
    { key: "r", header: "Yêu cầu", render: (e) => e.load.requirements || "—" },
    { key: "l", header: "Giải pháp quá hạn", render: (e) => e.load.solutionsOverdue > 0 ? <b className="late">{e.load.solutionsOverdue}</b> : (e.load.solutions ? 0 : "—") },
    { key: "id", header: "SYS ID", render: (e) => <code title={e.id}>{e.id.slice(0, 8)}…</code> },
  ];
  return <PagedList dataset="project_plan" title="Nhân sự" placeholder="Tìm theo tên, mã NV hoặc SYS ID"
    description="Nhân viên của phòng (danh sách SYS) và những người xuất hiện bằng ID nhân viên ở dự án, giải pháp, yêu cầu — gom theo SYS EmployeeId."
    load={(p) => sysApi.employees({ q: p.q, page: p.page, pageSize: PAGE_SIZE, dir: p.dir, roster: p.state === "other" ? false : p.state === "all" ? undefined : true })}
    cols={cols} rowKey={(e) => e.id} stateTabs={tabs} defaultState="roster" stats={<EmployeesStats />} />;
}

export function SysEmployeeDetailPage() {
  const { id = "" } = useParams();
  const res = useAsync(() => sysApi.employee(id), [id]);
  if (res.loading) return <LoadingState label="Đang tải từ ETEK Backend…" />;
  if (res.error) return res.error.status === 404
    ? <><EmptyState title="Không thấy nhân viên này trong dữ liệu đã đồng bộ" hint="ID không có trong danh sách nhân viên phòng và không xuất hiện ở dự án, giải pháp hay yêu cầu nào." /><Link className="btn" to="/employees">Về danh sách</Link></>
    : <Problem error={res.error} retry={res.reload} />;
  const { employee: e, projects, solutions, requirements, groups } = res.data!;
  const l = e.load;
  return (
    <>
      <PageHeader title={e.name ?? "(chưa có tên)"} description={"SYS employee ID: " + e.id} actions={<Link className="btn" to="/employees">← Danh sách</Link>} />
      <EmployeeDetailStats load={l} projects={projects} solutions={solutions} />
      <EmployeeTimelineChart timeline={res.data!.timeline} />
      <div className="grid-2">
        <Card title="Nhận diện">
          <dl className="dl">
            <dt>Mã nhân viên</dt><dd>{txt(e.code)}</dd>
            <dt>Nhóm</dt><dd>{groups && groups.length ? groups.map((g) => g.name ?? g.code).join(" · ") : "—"}</dd>
            <dt>Thuộc danh sách nhân viên phòng</dt><dd>{e.inRoster ? "Có" : "Không (chỉ xuất hiện trong dữ liệu)"}</dd>
            <dt>Nhận diện qua</dt><dd>{e.sources.map((s) => SOURCE_LABEL[s] ?? s).join(" · ")}</dd>
            <dt>Cách ghi tên trong SYS</dt><dd>{e.nameVariants.length ? e.nameVariants.join(" · ") : "—"}</dd>
          </dl>
        </Card>
        <Card title="Dự án tham gia" subtitle={"Theo vai trò · " + projects.length}>
          {projects.length === 0 ? <EmptyState title="Chưa tham gia dự án nào" /> : <ul className="plain-list">{projects.map((p) => <li key={p.id}><Link className="ent-link" to={"/projects/" + encodeURIComponent(p.id)}>{txt(p.code)}</Link> {txt(p.name)} {p.state && <StateBadge kind="project" state={p.state} />} {p.role && <Badge tone="blue">{p.role}</Badge>}</li>)}</ul>}
        </Card>
      </div>
      <div className="grid-2">
        <Card title="Giải pháp nhận" subtitle={"Theo ReceiverId · " + solutions.length}>
          {solutions.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain-list">{solutions.map((s) => <li key={s.id}><Link className="ent-link" to={"/solutions/" + encodeURIComponent(s.id)}>{txt(s.code)}</Link> {txt(s.name)} {s.state && <StateBadge kind="item" state={s.state} />}</li>)}</ul>}
        </Card>
        <Card title="Yêu cầu khách hàng nhận" subtitle={"Theo Reciever · " + requirements.length}>
          {requirements.length === 0 ? <EmptyState title="Không có" /> : <ul className="plain-list">{requirements.map((r) => <li key={r.id}><Link className="ent-link" to={"/requirements/" + encodeURIComponent(r.id)}>{txt(r.code)}</Link> {txt(r.name)}</li>)}</ul>}
        </Card>
      </div>
    </>
  );
}

// ---------------- plan assignees = SYS user ACCOUNTS (a different id space from employees) ----------------
export function SysAssigneesPage() {
  const nav = useNavigate();
  const cols: Col<AssigneeItem>[] = [
    { key: "name", sort: "name", header: "Tài khoản SYS", render: (a) => <Link className="ent-link" to={"/tasks?assignee=" + encodeURIComponent(a.id)}>{a.name ?? "(chưa có tên)"}</Link> },
    { key: "i", header: "Mục kế hoạch", render: (a) => a.load.planItems },
    { key: "d", header: "Xong", render: (a) => a.load.planDone },
    { key: "o", header: "Đang mở", render: (a) => a.load.planOpen },
    { key: "l", header: "Quá hạn", render: (a) => a.load.planOverdue > 0 ? <b className="late">{a.load.planOverdue}</b> : 0 },
    { key: "x", header: "Không tính", render: (a) => a.load.planExcluded },
    { key: "id", header: "SYS UserId", render: (a) => <code title={a.id}>{a.id.slice(0, 8)}…</code> },
  ];
  return <PagedList dataset="project_plan" title="Tài khoản phụ trách mục kế hoạch (SYS)" placeholder="Tìm theo tài khoản hoặc SYS UserId"
    description="Mục kế hoạch của dự án được gán cho tài khoản người dùng SYS (ListIdUserId / MainUserId). Bấm vào một tài khoản để xem các mục của tài khoản đó."
    load={(p) => sysApi.planAssignees({ q: p.q, page: p.page, pageSize: PAGE_SIZE, dir: p.dir })} cols={cols} rowKey={(a) => a.id} onRow={(a) => nav("/tasks?assignee=" + encodeURIComponent(a.id))} stats={<AssigneesStats />} />;
}
