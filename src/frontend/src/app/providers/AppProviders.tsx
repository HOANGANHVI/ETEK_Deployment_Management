import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { BrowserRouter } from "react-router-dom";
import type { AppNotification, Dataset, Employee, Role } from "../../shared/types";
import { dataService } from "../../shared/api/dataService";
import { buildDomain, type Domain } from "../../shared/utils/domain";
import { todayVN } from "../../shared/utils/date";

// DEMO users for the role simulator (UI preview only – NOT a security mechanism).
export const DEMO_USERS: Record<Role, { employeeId: string; label: string }> = {
  DepartmentHead: { employeeId: "e01", label: "Trưởng phòng" },
  TeamLead: { employeeId: "e06", label: "Trưởng nhóm" },
  Employee: { employeeId: "e07", label: "Nhân viên" },
};

interface AppState {
  loading: boolean; error: string | null; reload: () => void;
  domain: Domain | null; dataset: Dataset | null;
  role: Role; setRole: (r: Role) => void; user: Employee | null;
  notifications: AppNotification[]; readIds: Set<string>; unreadCount: number;
  markRead: (id: string) => void; markAllRead: () => void; resetRead: () => void;
}
const Ctx = createContext<AppState | null>(null);
const LS_ROLE = "etek-demo-role", LS_READ = "etek-demo-read";

const lsGet = (k: string): string | null => { try { return localStorage.getItem(k); } catch { return null; } };
const lsSet = (k: string, v: string) => { try { localStorage.setItem(k, v); } catch { /* ignore */ } };

export function AppProviders({ children }: { children: ReactNode }) {
  const [dataset, setDataset] = useState<Dataset | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);
  const [role, setRoleState] = useState<Role>(() => (lsGet(LS_ROLE) as Role) in DEMO_USERS ? (lsGet(LS_ROLE) as Role) : "DepartmentHead");
  const [extraRead, setExtraRead] = useState<Set<string> | null>(() => {
    const raw = lsGet(LS_READ);
    try { return raw ? new Set<string>(JSON.parse(raw)) : null; } catch { return null; }
  });

  useEffect(() => {
    let alive = true;
    setError(null);
    dataService.getDataset().then((d) => alive && setDataset(d)).catch((e) => alive && setError(String(e?.message ?? e)));
    return () => { alive = false; };
  }, [tick]);

  const today = useMemo(() => todayVN(), []);
  const user = useMemo(() => dataset?.employees.find((e) => e.id === DEMO_USERS[role].employeeId) ?? null, [dataset, role]);

  const domain = useMemo(() => {
    if (!dataset || !user) return null;
    let scope: Set<string> | null = null;
    if (role === "TeamLead") scope = new Set(dataset.employees.filter((e) => e.teamId === user.teamId).map((e) => e.id));
    if (role === "Employee") scope = new Set([user.id]);
    return buildDomain(dataset, today, scope);
  }, [dataset, user, role, today]);

  const notifications = useMemo(() => {
    if (!dataset || !domain) return [];
    return dataset.notifications.filter((n) => {
      if (!n.entity) return true;
      if (n.entity.type === "task") return domain.tasks.some((t) => t.id === n.entity!.id);
      if (n.entity.type === "project") return domain.projects.some((p) => p.id === n.entity!.id);
      return true;
    });
  }, [dataset, domain]);

  // Initial read state: every third notification is already read (sample).
  const baseRead = useMemo(() => new Set((dataset?.notifications ?? []).filter((_, i) => i % 3 === 0).map((n) => n.id)), [dataset]);
  const readIds = extraRead ?? baseRead;
  const persist = (s: Set<string>) => { setExtraRead(s); lsSet(LS_READ, JSON.stringify([...s])); };

  const value: AppState = {
    loading: !dataset && !error, error, reload: () => setTick((t) => t + 1),
    domain, dataset, role,
    setRole: (r) => { setRoleState(r); lsSet(LS_ROLE, r); },
    user, notifications, readIds,
    unreadCount: notifications.filter((n) => !readIds.has(n.id)).length,
    markRead: useCallback((id: string) => persist(new Set(readIds).add(id)), [readIds]),
    markAllRead: () => persist(new Set(notifications.map((n) => n.id).concat([...readIds]))),
    resetRead: () => { setExtraRead(null); try { localStorage.removeItem(LS_READ); } catch { /* ignore */ } },
  };
  return <BrowserRouter><Ctx.Provider value={value}>{children}</Ctx.Provider></BrowserRouter>;
}

export function useApp(): AppState {
  const v = useContext(Ctx);
  if (!v) throw new Error("useApp must be used inside AppProviders");
  return v;
}
/** For pages rendered only after data is ready. */
export function useDomain(): Domain {
  const { domain } = useApp();
  if (!domain) throw new Error("Domain not ready");
  return domain;
}
