import type { Domain } from "./domain";
import { allocatePlanned, capacityHours, HIGH_UTILIZATION_PCT } from "./domain";
import { eachDay } from "./date";

export interface WorkloadFilter { from: string; to: string; teamId?: string; employeeId?: string; projectId?: string }
export interface Row { date: string; employeeId: string; projectId: string; teamId: string; planned: number; actual: number }

/** Planned (from task plans) and Actual (work-diary reported) are kept in SEPARATE fields. */
export function workloadRows(d: Domain, f: WorkloadFilter): Row[] {
  const empTeam = (id: string) => d.employeeById.get(id)?.teamId ?? "";
  const keep = (employeeId: string, projectId: string) =>
    (!f.employeeId || employeeId === f.employeeId) && (!f.teamId || empTeam(employeeId) === f.teamId) && (!f.projectId || projectId === f.projectId);
  const map = new Map<string, Row>();
  const touch = (date: string, employeeId: string, projectId: string) => {
    const k = `${date}|${employeeId}|${projectId}`;
    let r = map.get(k);
    if (!r) map.set(k, (r = { date, employeeId, projectId, teamId: empTeam(employeeId), planned: 0, actual: 0 }));
    return r;
  };
  for (const a of allocatePlanned(d.tasks, f.from, f.to)) if (keep(a.employeeId, a.projectId)) touch(a.date, a.employeeId, a.projectId).planned += a.hours;
  const visible = new Set(d.tasks.map((t) => t.id));
  for (const e of d.dataset.diary) {
    if (e.date < f.from || e.date > f.to || !visible.has(e.taskId)) continue;
    const t = d.taskById.get(e.taskId)!;
    if (keep(e.employeeId, t.projectId)) touch(e.date, e.employeeId, t.projectId).actual += e.hours;
  }
  return [...map.values()];
}

export function sumBy<K extends string>(rows: Row[], key: (r: Row) => K) {
  const m = new Map<K, { planned: number; actual: number }>();
  for (const r of rows) {
    const c = m.get(key(r)) ?? { planned: 0, actual: 0 };
    c.planned += r.planned; c.actual += r.actual; m.set(key(r), c);
  }
  return m;
}
export function dailySeries(rows: Row[], from: string, to: string) {
  const m = sumBy(rows, (r) => r.date);
  return eachDay(from, to).map((date) => ({ date, planned: Math.round((m.get(date)?.planned ?? 0) * 10) / 10, actual: m.get(date)?.actual ?? 0 }));
}
export { capacityHours, HIGH_UTILIZATION_PCT };
