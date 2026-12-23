import { createContext, useContext, useEffect, useState } from "react";
import { NavLink, Outlet, useLocation } from "react-router-dom";
import { Icon, type IconName } from "../../shared/components/Icon";
import { DataVersion, instantVn, sysApi, useAsync, type Async, type SourceStatus } from "./sysApi";

const SourceCtx = createContext<Async<SourceStatus> | null>(null);
export function useSource(): Async<SourceStatus> {
  const v = useContext(SourceCtx);
  if (!v) throw new Error("useSource must be used inside SysShell");
  return v;
}

interface NavItem { to: string; label: string; icon: IconName; partial?: boolean }
export const SYS_NAV: { group: string; items: NavItem[] }[] = [
  { group: "NGUỒN SYS", items: [
    { to: "/", label: "Tổng quan nguồn", icon: "dashboard" },
    { to: "/reports", label: "Báo cáo One Page", icon: "report" },
    { to: "/projects", label: "Dự án", icon: "folder" },
    { to: "/solutions", label: "Giải pháp", icon: "layers" },
    { to: "/requirements", label: "Yêu cầu khách hàng", icon: "report" },
    { to: "/employees", label: "Nhân sự", icon: "users" },
    { to: "/assignees", label: "Tài khoản phụ trách mục KH", icon: "users" },
    { to: "/hrm-links", label: "Ánh xạ nhân viên HRM", icon: "users" },
    { to: "/workload", label: "Workload", icon: "chart" },
    { to: "/tasks", label: "Theo dõi công việc", icon: "tasks" },
    { to: "/overdue", label: "Công việc quá hạn", icon: "alert" },
  ] },
  { group: "CHƯA ĐỦ DỮ LIỆU (PARTIAL)", items: [
    { to: "/notifications", label: "Thông báo", icon: "bell", partial: true },
  ] },
  { group: "SYSTEM", items: [{ to: "/administration", label: "Đồng bộ & Quản trị", icon: "settings" }] },
];

/** Most recent successful sync across datasets (UTC ISO) or null. */
export function lastSync(s: SourceStatus | null): string | null {
  const t = (s?.datasets ?? []).map((d) => d.lastSuccessAt).filter((x): x is string => !!x).sort();
  return t.length ? t[t.length - 1] : null;
}

function SourceBadge() {
  const { data, error, loading } = useSource();
  const failing = (data?.datasets ?? []).filter((d) => d.lastRun && (d.lastRun.status === "Failed" || d.lastRun.status === "Partial"));
  const last = lastSync(data);
  return (
    <div className="source-info" aria-live="polite">
      <span className="source-chip sys" title="Dữ liệu đọc từ SYS qua ETEK Backend (chỉ đọc). Không có dữ liệu mẫu ở chế độ này.">SYS DATA</span>
      <small>
        {loading ? "Đang kiểm tra nguồn…" : error ? "Backend không phản hồi" : last ? `Đồng bộ gần nhất: ${instantVn(last)}` : "Chưa có lần đồng bộ thành công"}
      </small>
      {failing.length > 0 && <span className="source-chip warn" title={failing.map((f) => `${f.dataset}: ${f.lastRun!.status} ${f.lastRun!.errorCode ?? ""}`).join("\n")}>Sync lỗi/không đủ: {failing.length}</span>}
    </div>
  );
}

const LIST_PAGES: Record<string, string> = { projects: "projects", solutions: "solutions", requirements: "requirements", employees: "employees" };
const DETAIL_PAGES: Record<string, string> = { projects: "project", solutions: "solution", requirements: "requirement", employees: "employee" };

/** Which data opening this path should refresh. Summary pages (overview, workload, tasks) rely on the daily sync. */
export function refreshTarget(path: string): { page: string; id?: string } | null {
  const [section, id] = path.split("/").filter(Boolean);
  if (!section || !LIST_PAGES[section]) return null;
  return id ? { page: DETAIL_PAGES[section]!, id } : { page: LIST_PAGES[section]! };
}

/** Shows the stored data at once, then asks the backend to re-read SYS if it is stale. */
function usePageRefresh(path: string, onChanged: () => void) {
  const [state, setState] = useState<{ busy: boolean; error: string | null }>({ busy: false, error: null });
  useEffect(() => {
    const target = refreshTarget(path);
    setState({ busy: !!target, error: null });
    if (!target) return;
    let alive = true;
    sysApi.refresh(target.page, target.id)
      .then((r) => { if (!alive) return; setState({ busy: false, error: r?.error ?? null }); if (r?.changed) onChanged(); })
      .catch(() => alive && setState({ busy: false, error: null }));   // the page itself already reports a backend outage
    return () => { alive = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [path]);
  return state;
}

export function SysShell() {
  const [version, setVersion] = useState(0);
  const source = useAsync(sysApi.source, []);
  const [collapsed, setCollapsed] = useState(() => window.innerWidth < 1100);
  const loc = useLocation();
  const refresh = usePageRefresh(loc.pathname, () => { setVersion((v) => v + 1); source.reload(); });
  return (
    <SourceCtx.Provider value={source}>
      <div className="app">
        <aside className={`sidebar ${collapsed ? "collapsed" : ""}`}>
          <div className="brand"><span className="logo">E</span>{!collapsed && <div><strong>ETEK</strong><small>Deployment Management</small></div>}</div>
          <nav>
            {SYS_NAV.map((g) => (
              <div key={g.group} className="nav-group">
                {!collapsed && <span className="nav-title">{g.group}</span>}
                {g.items.map((i) => (
                  <NavLink key={i.to} to={i.to} end={i.to === "/"} className={({ isActive }) => `nav-item ${isActive ? "active" : ""} ${i.partial ? "partial" : ""}`} title={collapsed ? i.label : undefined}>
                    <Icon name={i.icon} /><span className="nav-label">{i.label}</span>
                  </NavLink>
                ))}
              </div>
            ))}
          </nav>
          <button className="collapse-btn" onClick={() => setCollapsed((c) => !c)} aria-label="Thu gọn/mở rộng menu">
            <Icon name={collapsed ? "chevronR" : "chevronL"} />{!collapsed && <span>Thu gọn</span>}
          </button>
        </aside>
        <div className="main">
          <header className="topbar">
            <button className="icon-btn menu-btn" onClick={() => setCollapsed((c) => !c)} aria-label="Menu"><Icon name="menu" /></button>
            <div className="crumbs"><strong>{loc.pathname === "/" ? "Tổng quan nguồn SYS" : "ETEK · SYS (chỉ đọc)"}</strong></div>
            {refresh.busy && <small className="muted" aria-live="polite">Đang làm mới…</small>}
            {refresh.error && <span className="source-chip warn" title={refresh.error}>Làm mới lỗi</span>}
            <SourceBadge />
          </header>
          <main className="content"><DataVersion.Provider value={version}><Outlet /></DataVersion.Provider></main>
        </div>
      </div>
    </SourceCtx.Provider>
  );
}
