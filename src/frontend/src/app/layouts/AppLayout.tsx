import { useEffect, useMemo, useRef, useState } from "react";
import { NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import { Icon, type IconName } from "../../shared/components/Icon";
import { Breadcrumb, ErrorState, LoadingState } from "../../shared/components/ui";
import { DEMO_USERS, useApp } from "../providers/AppProviders";
import { ROLE_LABEL, initials } from "../../shared/utils/format";
import type { Role } from "../../shared/types";
import { TaskDrawer } from "../../features/tasks/TaskDrawer";

interface NavItem { to: string; label: string; icon: IconName }
const NAV: { group: string; items: NavItem[] }[] = [
  { group: "OVERVIEW", items: [{ to: "/", label: "Dashboard", icon: "dashboard" }] },
  { group: "WORK MANAGEMENT", items: [
    { to: "/employees", label: "Nhân sự", icon: "users" }, { to: "/projects", label: "Dự án", icon: "folder" },
    { to: "/solutions", label: "Giải pháp", icon: "layers" }, { to: "/tasks", label: "Theo dõi công việc", icon: "tasks" },
    { to: "/overdue", label: "Công việc quá hạn", icon: "alert" }] },
  { group: "ANALYTICS", items: [{ to: "/workload", label: "Workload", icon: "chart" }, { to: "/reports", label: "Báo cáo", icon: "report" }] },
  { group: "SYSTEM", items: [{ to: "/notifications", label: "Thông báo", icon: "bell" }, { to: "/administration", label: "Quản trị", icon: "settings" }] },
];
const LABELS: Record<string, string> = Object.fromEntries(NAV.flatMap((g) => g.items.map((i) => [i.to.slice(1), i.label])));

function AppSidebar({ collapsed, onToggle }: { collapsed: boolean; onToggle: () => void }) {
  return (
    <aside className={`sidebar ${collapsed ? "collapsed" : ""}`}>
      <div className="brand"><span className="logo">E</span>{!collapsed && <div><strong>ETEK</strong><small>Deployment Management</small></div>}</div>
      <nav>
        {NAV.map((g) => (
          <div key={g.group} className="nav-group">
            {!collapsed && <span className="nav-title">{g.group}</span>}
            {g.items.map((i) => (
              <NavLink key={i.to} to={i.to} end={i.to === "/"} className={({ isActive }) => `nav-item ${isActive ? "active" : ""}`} title={collapsed ? i.label : undefined}>
                <Icon name={i.icon} /><span className="nav-label">{i.label}</span>
              </NavLink>
            ))}
          </div>
        ))}
      </nav>
      <button className="collapse-btn" onClick={onToggle} title={collapsed ? "Mở rộng menu" : "Thu gọn menu"} aria-label="Thu gọn/mở rộng menu">
        <Icon name={collapsed ? "chevronR" : "chevronL"} />{!collapsed && <span>Thu gọn</span>}
      </button>
    </aside>
  );
}

function GlobalSearch() {
  const { domain } = useApp();
  const nav = useNavigate();
  const [q, setQ] = useState("");
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const h = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", h);
    return () => document.removeEventListener("mousedown", h);
  }, []);
  const results = useMemo(() => {
    const s = q.trim().toLowerCase();
    if (!domain || s.length < 2) return [];
    const m = (...f: string[]) => f.some((x) => x.toLowerCase().includes(s));
    return [
      ...domain.employees.filter((e) => m(e.name, e.code)).slice(0, 3).map((e) => ({ k: "Nhân sự", label: e.name, sub: e.code, to: `/employees/${e.id}` })),
      ...domain.projects.filter((p) => m(p.name, p.code)).slice(0, 3).map((p) => ({ k: "Dự án", label: p.name, sub: p.code, to: `/projects/${p.id}` })),
      ...domain.solutions.filter((x) => m(x.name, x.code)).slice(0, 3).map((x) => ({ k: "Giải pháp", label: x.name, sub: x.code, to: `/solutions/${x.id}` })),
      ...domain.tasks.filter((t) => m(t.name, t.code)).slice(0, 4).map((t) => ({ k: "Công việc", label: t.name, sub: t.code, to: `/tasks?task=${t.id}` })),
    ];
  }, [q, domain]);
  return (
    <div className="gsearch" ref={ref}>
      <label className="search-input"><Icon name="search" size={16} />
        <input value={q} placeholder="Tìm nhân sự, dự án, công việc…" aria-label="Tìm kiếm toàn cục" onFocus={() => setOpen(true)} onChange={(e) => { setQ(e.target.value); setOpen(true); }} />
      </label>
      {open && q.trim().length >= 2 && (
        <div className="gresults">
          {results.length === 0 && <div className="gempty">Không tìm thấy kết quả</div>}
          {results.map((r) => (
            <button key={r.to} onClick={() => { nav(r.to); setOpen(false); setQ(""); }}>
              <em>{r.k}</em><span>{r.label}</span><small>{r.sub}</small>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

function AppHeader({ onMenu }: { onMenu: () => void }) {
  const { domain, role, setRole, user, unreadCount } = useApp();
  const loc = useLocation();
  const seg = loc.pathname.split("/").filter(Boolean);
  const items = useMemo(() => {
    const out: { label: string; to?: string }[] = [{ label: "Trang chủ", to: "/" }];
    if (seg.length === 0) return [{ label: "Dashboard" }];
    out.push({ label: LABELS[seg[0]] ?? seg[0], to: `/${seg[0]}` });
    if (seg[1] && domain) {
      const name = domain.employeeById.get(seg[1])?.name ?? domain.projectById.get(seg[1])?.name ?? domain.solutionById.get(seg[1])?.name ?? seg[1];
      out.push({ label: name });
    }
    return out;
  }, [seg.join("/"), domain]);
  const title = items[items.length - 1].label;
  return (
    <header className="topbar">
      <button className="icon-btn menu-btn" onClick={onMenu} aria-label="Menu"><Icon name="menu" /></button>
      <div className="crumbs"><Breadcrumb items={items} /><strong>{title}</strong></div>
      <GlobalSearch />
      <span className="sample-chip" title="Toàn bộ số liệu là dữ liệu mẫu, không lấy từ SYS">SAMPLE DATA</span>
      <NavLink to="/notifications" className="icon-btn bell" aria-label={`Thông báo (${unreadCount} chưa đọc)`}><Icon name="bell" />{unreadCount > 0 && <b>{unreadCount}</b>}</NavLink>
      <label className="role-select" title="Mô phỏng giao diện theo vai trò – không phải cơ chế bảo mật">
        <span>Vai trò demo</span>
        <select value={role} onChange={(e) => setRole(e.target.value as Role)}>
          {(Object.keys(DEMO_USERS) as Role[]).map((r) => <option key={r} value={r}>{ROLE_LABEL[r]}</option>)}
        </select>
      </label>
      <div className="user"><span className="avatar">{user ? initials(user.name) : "…"}</span><div><strong>{user?.name ?? "…"}</strong><small>{ROLE_LABEL[role]} (demo)</small></div></div>
    </header>
  );
}

export function AppLayout() {
  const { loading, error, reload } = useApp();
  const [collapsed, setCollapsed] = useState(() => window.innerWidth < 1100);
  const loc = useLocation();
  useEffect(() => { window.scrollTo(0, 0); }, [loc.pathname]);
  return (
    <div className="app">
      <AppSidebar collapsed={collapsed} onToggle={() => setCollapsed((c) => !c)} />
      <div className="main">
        <AppHeader onMenu={() => setCollapsed((c) => !c)} />
        <main className="content">
          {loading ? <LoadingState /> : error ? <ErrorState message={error} onRetry={reload} /> : <Outlet />}
        </main>
      </div>
      {!loading && !error && <TaskDrawer />}
    </div>
  );
}
