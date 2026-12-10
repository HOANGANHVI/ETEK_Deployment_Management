import { describe, expect, it } from "vitest";
import { generateDataset } from "./generate";
import { buildDomain, dueStateOf, allocatePlanned } from "../utils/domain";
import { addDays, todayVN } from "../utils/date";

const TODAY = "2026-12-02";
const ds = generateDataset(TODAY);
const dom = buildDomain(ds, TODAY, null);

describe("sample data", () => {
  it("has the required volume", () => {
    expect(ds.employees).toHaveLength(20);
    expect(ds.teams).toHaveLength(5);
    expect(ds.projects).toHaveLength(12);
    expect(ds.solutions).toHaveLength(20);
    expect(ds.tasks).toHaveLength(100);
    expect(ds.notifications).toHaveLength(50);
  });
  it("is deterministic", () => {
    expect(JSON.stringify(generateDataset(TODAY))).toBe(JSON.stringify(ds));
  });
  it("keeps references consistent (stable IDs)", () => {
    const p = new Set(ds.projects.map((x) => x.id)), s = new Map(ds.solutions.map((x) => [x.id, x]));
    const e = new Set(ds.employees.map((x) => x.id));
    for (const t of ds.tasks) {
      expect(p.has(t.projectId)).toBe(true);
      expect(e.has(t.assigneeId)).toBe(true);
      expect(s.get(t.solutionId)?.projectId).toBe(t.projectId);
    }
    for (const n of ds.notifications) if (n.entity?.type === "task") expect(dom.taskById.has(n.entity.id)).toBe(true);
  });
  it("never counts completed tasks as overdue", () => {
    for (const t of dom.tasks) if (t.status === "Completed") expect(t.dueState).toBe("Completed");
    expect(dom.tasks.filter((t) => t.dueState === "Overdue").every((t) => t.status !== "Completed")).toBe(true);
  });
  it("covers every status and due state", () => {
    for (const st of ["NotStarted", "InProgress", "Waiting", "Review", "Completed"]) expect(dom.tasks.some((t) => t.status === st)).toBe(true);
    for (const d of ["NotDue", "DueToday", "Overdue", "Completed"]) expect(dom.tasks.some((t) => t.dueState === d)).toBe(true);
  });
  it("has completed, at-risk and in-progress projects", () => {
    expect(dom.projects.some((p) => p.status === "Completed")).toBe(true);
    const risk = dom.projects.filter((p) => p.atRisk).length;
    expect(risk).toBeGreaterThanOrEqual(2);
    expect(risk).toBeLessThanOrEqual(9);
  });
  it("has a mix of workload utilization", () => {
    const hi = dom.employees.filter((e) => e.highWorkload).length;
    console.log("utilization", dom.employees.map((e) => e.utilization).join(","));
    expect(hi).toBeGreaterThanOrEqual(1);
    expect(hi).toBeLessThan(15);
  });
});

describe("domain rules", () => {
  it("derives due state from dates only", () => {
    expect(dueStateOf({ status: "InProgress", plannedDue: "2026-12-01" }, TODAY)).toBe("Overdue");
    expect(dueStateOf({ status: "InProgress", plannedDue: TODAY }, TODAY)).toBe("DueToday");
    expect(dueStateOf({ status: "NotStarted", plannedDue: "2026-12-03" }, TODAY)).toBe("NotDue");
    expect(dueStateOf({ status: "Completed", plannedDue: "2026-01-01" }, TODAY)).toBe("Completed");
  });
  it("allocates planned hours without losing hours inside the range", () => {
    const t = { ...ds.tasks[0], plannedStart: "2026-11-30", plannedDue: "2026-12-04", plannedHours: 20 };
    const sum = allocatePlanned([t], "2026-11-01", "2026-12-31").reduce((s, a) => s + a.hours, 0);
    expect(Math.round(sum)).toBe(20);
  });
  it("todayVN returns ISO date", () => {
    expect(todayVN()).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(addDays("2026-02-28", 1)).toBe("2026-03-01");
  });
});
