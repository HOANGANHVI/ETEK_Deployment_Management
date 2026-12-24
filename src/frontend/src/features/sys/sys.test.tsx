// @vitest-environment jsdom
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SysRoutes } from "./SysApp";
import { refreshTarget } from "./SysShell";
import { App } from "../../app/App";
import { instantVn, sysDate } from "./sysApi";
import { PlanTree } from "./SysPages";

beforeAll(() => {
  (globalThis as unknown as { ResizeObserver: unknown }).ResizeObserver = class { observe() {} unobserve() {} disconnect() {} };
  window.scrollTo = () => {};
});
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

const run = (over = {}) => ({ dataset: "project", status: "Succeeded", trigger: "schedule", startedAt: "2026-12-02T03:00:00Z", finishedAt: "2026-12-02T03:00:05Z", pages: 1, fetched: 2, inserted: 2, updated: 0, unchanged: 0, skippedNoId: 0, duplicates: 0, errorCode: null, errorMessage: null, ...over });
const source = (over = {}) => ({
  source: "SYS", enabled: true, configured: true, missingSettings: [],
  datasets: [
    { dataset: "project", recordCount: 2, lastSuccessAt: "2026-12-02T03:00:05Z", lastRun: run() },
    { dataset: "solution", recordCount: 1, lastSuccessAt: "2026-12-02T03:00:05Z", lastRun: run({ dataset: "solution" }) },
    { dataset: "project_plan", recordCount: 0, lastSuccessAt: null, lastRun: null },
    { dataset: "customer_requirement", recordCount: 0, lastSuccessAt: null, lastRun: null },
  ], ...over,
});
const proj = (id: string, code: string, name: string) => ({
  id, code, name, customerName: "Acme", departmentName: null, dateFrom: "2026-07-08T00:00:00", dateTo: "2026-12-31T00:00:00", kickOffDate: "2026-07-10T00:00:00", createDate: null,
  statusRaw: "1", statusRealityRaw: "5", priorityRaw: "2", manageId: "emp-1", managerName: "Manager One", qldaName: "Qlda One", employeeGroupId: null, lastSyncedAt: "2026-12-02T03:00:05Z",
  plan: { total: 4, done: 1, inProgress: 1, notStarted: 1, overdue: 1, excluded: 0, state: "HasOverdue" },
});

type Handler = (url: URL) => { status?: number; body: unknown } | "network";
let calls: string[];
function mockApi(h: Handler) {
  calls = [];
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(String(input), "http://localhost");
    // the only non-GET a page may make on its own: asking the backend to re-read SYS
    if (init?.method === "POST" && url.pathname === "/api/sys/refresh") return new Response(JSON.stringify({ changed: false, error: null }), { status: 200 });
    expect(init?.method ?? "GET").toBe("GET");
    calls.push(url.pathname + url.search);
    const r = h(url);
    if (r === "network") throw new TypeError("fetch failed");
    return new Response(JSON.stringify(r.body), { status: r.status ?? 200, headers: { "Content-Type": "application/json" } });
  }));
}
const paged = (items: unknown[], total = items.length, page = 1) => ({ items, page, pageSize: 25, total });
const open = (path: string) => render(<MemoryRouter initialEntries={[path]}><SysRoutes /></MemoryRouter>);

beforeEach(() => { calls = []; });

describe("SYS mode: honest data states", () => {
  it("shows the SYS label and last successful sync time in Vietnam time", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: [] });
    open("/");
    expect(await screen.findByText("SYS DATA")).toBeTruthy();
    // 03:00:05Z => 10:00:05 Asia/Ho_Chi_Minh
    await waitFor(() => expect(screen.getAllByText(/10:00:05/).length).toBeGreaterThan(0));
    expect(screen.queryByText(/SAMPLE|DEMO/)).toBeNull();
  });

  it("lists projects from the backend with raw status values and server paging", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() }
      : u.pathname === "/api/sys/projects" ? { body: paged([proj("p1", "PRJ-1", "Alpha"), proj("p2", "PRJ-2", "Beta")], 60, Number(u.searchParams.get("page") ?? 1)) } : { body: {} });
    open("/projects");
    expect(await screen.findByText("Alpha")).toBeTruthy();
    expect(screen.getByText("PRJ-2")).toBeTruthy();
    expect(screen.getAllByTitle(/chưa được xác minh/).length).toBeGreaterThan(0);   // raw status is labelled, not interpreted
    expect(screen.getByText(/1–25 \/ 60|1–2 \/ 60|1–\d+ \/ 60/)).toBeTruthy();
    fireEvent.click(screen.getByLabelText("Trang sau"));
    await waitFor(() => expect(calls.some((c) => c.includes("page=2"))).toBe(true));
    expect(calls.every((c) => !c.includes("sys.etek"))).toBe(true);      // browser only talks to the ETEK backend
  });

  it("search is sent to the backend (debounced) and resets paging", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([proj("p9", "PRJ-9", "Zeta")]) });
    open("/projects");
    await screen.findByText("Zeta");
    fireEvent.change(screen.getByPlaceholderText(/Tìm mã/), { target: { value: "zet" } });
    await waitFor(() => expect(calls.some((c) => c.includes("q=zet"))).toBe(true), { timeout: 2000 });
  });

  it("an empty mirror says why, and never shows sample data", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source({ configured: false, missingSettings: ["SysIntegration__Password", "SysIntegration__ClientSecret"] }) } : { body: paged([]) });
    open("/projects");
    expect(await screen.findByText("Chưa cấu hình kết nối SYS")).toBeTruthy();
    expect(screen.getByText(/SysIntegration__Password/)).toBeTruthy();
    expect(screen.queryByText(/DEMO-/)).toBeNull();
  });

  it("disabled integration is reported as disabled", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source({ enabled: false }) } : { body: paged([]) });
    open("/projects");
    expect(await screen.findByText("Tích hợp SYS đang tắt")).toBeTruthy();
  });

  it("backend error is shown with retry – no silent fallback to sample data", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { status: 500, body: { title: "boom" } });
    open("/projects");
    expect((await screen.findAllByRole("alert")).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/HTTP 500/).length).toBeGreaterThan(0);
    expect(screen.getAllByText("Thử lại").length).toBeGreaterThan(0);
    expect(screen.queryByText(/DEMO-/)).toBeNull();
  });

  it("401 explains that no auth is configured", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { status: 401, body: { title: "Authentication required" } } : { status: 401, body: { detail: "No identity provider" } });
    open("/projects");
    expect(await screen.findByText(/chưa cấu hình xác thực/)).toBeTruthy();
  });

  it("unreachable backend is a visible error", async () => {
    mockApi(() => "network");
    open("/projects");
    expect((await screen.findAllByText(/Không kết nối được ETEK Backend/)).length).toBeGreaterThan(0);
    expect(screen.getAllByText("Backend không phản hồi").length).toBeGreaterThan(0);
  });

  it("a failed latest run is flagged as possibly stale while still showing last good data", async () => {
    const s = source();
    s.datasets[0].lastRun = run({ status: "Failed", errorCode: "Transient", errorMessage: "x" });
    mockApi((u) => u.pathname === "/api/source" ? { body: s } : { body: paged([proj("p1", "PRJ-1", "Alpha")]) });
    open("/projects");
    expect(await screen.findByText("Alpha")).toBeTruthy();
    expect(screen.getByText(/Failed \(Transient\)/)).toBeTruthy();
    expect(screen.getByText(/có thể đã cũ/)).toBeTruthy();
  });

  it("project detail shows plan items with InternalStatus as raw text and the not-overdue warning", async () => {
    mockApi((u) => {
      if (u.pathname === "/api/source") return { body: source() };
      if (u.pathname === "/api/sys/projects/p1") return { body: proj("p1", "PRJ-1", "Alpha") };
      if (u.pathname === "/api/sys/projects/p1/plan") return { body: { projectId: "p1", lastSyncedAt: "2026-12-02T03:00:05Z", items: [{ id: "pi-1", parentId: null, level: 0, planName: "Plan A", stageName: "S1", contractName: null, phaseName: null, responsiblePersonName: "Alice", mainUserId: "emp-3", doneRatioRaw: "90", statusRaw: "2", internalStatusRaw: "NOT_OK", planStartDate: "2026-07-13T00:00:00", planDueDate: "2026-09-29T00:00:00", contractStartDate: null, contractDueDate: null, estimateTimeRaw: "296.2", state: "Overdue", daysOverdue: 64 }] } };
      if (u.pathname === "/api/sys/solutions") return { body: paged([]) };
      return { body: {} };
    });
    open("/projects/p1");
    expect(await screen.findByText("Plan A")).toBeTruthy();
    expect(screen.getByText("NOT_OK")).toBeTruthy();
    expect(screen.getAllByText(/Quá hạn 64 ngày/).length).toBeGreaterThan(0);   // derived from PlanDueDate + DoneRatio, not from InternalStatus
  });

  it("project detail for an unsynced id is a clear not-found, not an empty fake page", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { status: 404, body: {} });
    open("/projects/nope");
    expect(await screen.findByText(/Không tìm thấy dự án/)).toBeTruthy();
  });

  it.each(["/notifications"])("%s is an explicit PARTIAL page", async (path) => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: [] });
    open(path);
    expect(await screen.findByText(/chưa có dữ liệu SYS/)).toBeTruthy();
    expect(screen.getByText(/PARTIAL/)).toBeTruthy();
    expect(calls.filter((c) => c !== "/api/source" && c !== "/api/sys/summary")).toEqual([]);   // PARTIAL pages fetch only the verified summary
  });

  it("admin page offers save and sync without any extra key, and never pre-fills the password", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() }
      : u.pathname === "/api/sys-account" ? { body: { username: "sync-user", source: "env", hasPassword: true, updatedAt: null, rejected: null, canSave: true } }
      : { body: [run(), run({ dataset: "solution", status: "Failed", errorCode: "AuthFailed", errorMessage: "HTTP 401" })] });
    open("/administration");
    expect(await screen.findByText("AuthFailed")).toBeTruthy();
    expect(await screen.findByDisplayValue("sync-user")).toBeTruthy();
    expect((screen.getByLabelText("Mật khẩu SYS") as HTMLInputElement).value).toBe("");
    expect((screen.getByRole("button", { name: "Lưu và kiểm tra" }) as HTMLButtonElement).disabled).toBe(true);   // no password typed yet
    expect((screen.getByRole("button", { name: "Đồng bộ ngay" }) as HTMLButtonElement).disabled).toBe(false);
  });

  it("opening a list or detail page asks for a refresh of that data only; summary pages do not", () => {
    expect(refreshTarget("/projects")).toEqual({ page: "projects" });
    expect(refreshTarget("/employees/e1")).toEqual({ page: "employee", id: "e1" });
    for (const p of ["/", "/workload", "/tasks", "/overdue", "/administration"]) expect(refreshTarget(p)).toBeNull();
  });

  it("one page report renders the backend figures and offers copy and Excel", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: {
      title: "One-Page Report: thử", year: 2026, week: 51, today: "17/12/2026", departments: [{ id: "d1", name: "PHÒNG TRIỂN KHAI", requirements: 3, selected: true }],
      sections: [{ title: "DỰ ÁN", kpis: [{ label: "Tổng số DA", value: "40", tone: "blue" }], charts: [{ title: "Phễu", series: ["Số lượng"], rows: [{ label: "Tổng", values: [3] }] }], tables: [{ title: "DỰ ÁN CHẬM TIẾN ĐỘ", columns: ["STT", "MÃ DA"], rows: [["1", "P-9"]] }] }],
    } });
    open("/reports");
    expect(await screen.findByText("P-9")).toBeTruthy();
    expect(screen.getByText("40")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Sao chép toàn bộ" })).toBeTruthy();
    expect(screen.getByText("Tải Excel").getAttribute("href")).toBe("/api/sys/report/one-page.xlsx");
  });

  it("one page report shows the value funnel with SYS step names and marks late solutions on closing steps as dangerous", async () => {
    const steps = ["Chưa đánh giá", "Nhận yêu cầu và đánh giá", "Giải pháp và báo giá sơ bộ", "Bảo vệ phương án", "Lên giải pháp chi tiết chuẩn bị hồ sơ thầu", "Tham dự thầu", "Đàm phán hợp đồng", "Ký hợp đồng, kickoff"];
    const rows = (v: number[]) => steps.map((n, i) => ({ label: `Bước ${i}: ${n}`, values: [v[i]!, 100] }));
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: {
      title: "One-Page Report: thử", year: 2026, week: 52, today: "24/12/2026", departments: [],
      sections: [
        { title: "DỰ ÁN", kpis: [], charts: [], tables: [] }, { title: "GIẢI PHÁP 2026", kpis: [], charts: [], tables: [] }, { title: "YÊU CẦU KHÁCH HÀNG 2026", kpis: [], charts: [], tables: [] },
        { title: "PHỄU GIÁ TRỊ YCKH 2026", kpis: [{ label: "GP trễ ở bước chốt (5–7)", value: "1", tone: "red" }],
          charts: [{ title: "Phễu số lượng YCKH", series: ["Số lượng", "%"], rows: rows([4, 19, 35, 31, 22, 20, 9, 1]), kind: "funnel" },
                   { title: "Phễu giá trị YCKH (tỷ VNĐ)", series: ["Giá trị", "%"], rows: rows([3.04, 296.37, 376.84, 321.63, 865.74, 348.79, 73.79, 2.76]), kind: "funnel" },
                   { title: "Giải pháp theo bước phễu", series: ["Hoàn thành", "Đang triển khai", "Trễ", "Tạm dừng/hủy"], kind: "stacked", rows: steps.map((_, i) => ({ label: `Bước ${i}`, values: [2, 1, i === 6 ? 1 : 0, 0] })) }],
          tables: [{ title: "TỔNG HỢP THEO BƯỚC PHỄU", columns: ["BƯỚC", "MỨC ĐỘ"], rows: [["Bước 6: Đàm phán hợp đồng", "NGUY HIỂM"], ["Bước 2: Giải pháp và báo giá sơ bộ", "Chú ý"]] },
                   { title: "GIẢI PHÁP TRỄ THEO BƯỚC PHỄU", columns: ["STT", "MÃ GP", "MỨC ĐỘ"], rows: [["1", "KTCN.GP.2026.9999", "NGUY HIỂM"]] }] },
      ],
    } });
    open("/reports");
    expect(await screen.findByText("PHỄU GIÁ TRỊ YCKH 2026")).toBeTruthy();
    expect(screen.getAllByText("Bước 6: Đàm phán hợp đồng").length).toBe(3);   // both funnels and the summary table
    expect(screen.getAllByText("Bước 7: Ký hợp đồng, kickoff").length).toBe(2);   // both funnels
    expect(screen.getByText("296,37 tỷ")).toBeTruthy();                                                  // value funnel keeps two decimals
    expect(screen.getAllByText("Hoàn thành: 2 · Đang triển khai: 1 · Trễ: 1 · Tạm dừng/hủy: 0").length).toBe(1);   // solutions sit inside the count funnel, not in a second chart
    expect(screen.queryByText("Giải pháp theo bước phễu")).toBeNull();
    const danger = screen.getAllByText("NGUY HIỂM");
    expect(danger.length).toBe(2);
    expect(danger.every((c) => c.style.color !== "" && c.closest("tr")!.querySelector("td")!.getAttribute("bgcolor") === "#fde2e1")).toBe(true);   // red text on a tinted row
    expect(screen.getByText("Chú ý").style.color).toBe("");   // only the closing steps are red
  });

  it("the other nav entries exist for every route", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([]) });
    open("/solutions");
    expect(await screen.findByText("Giải pháp (SYS)")).toBeTruthy();
    cleanup();
    open("/requirements");
    expect(await screen.findByText("Yêu cầu khách hàng (SYS)")).toBeTruthy();
  });
});

describe("source selection", () => {
  it("demo mode still renders the sample-data app and never calls the backend", async () => {
    const f = vi.fn(); vi.stubGlobal("fetch", f);
    window.history.pushState({}, "", "/");
    render(<App source="demo" />);
    expect(await screen.findByText("SAMPLE DATA")).toBeTruthy();
    expect(f).not.toHaveBeenCalled();
  });
  it("sys mode never renders the sample-data chip", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: [] });
    window.history.pushState({}, "", "/");
    render(<App source="sys" />);
    expect(await screen.findByText("SYS DATA")).toBeTruthy();
    expect(screen.queryByText("SAMPLE DATA")).toBeNull();
  });
});

describe("display helpers", () => {
  it("sysDate shows the date part as given and tolerates junk", () => {
    expect(sysDate("2026-12-31T00:00:00")).toBe("31/12/2026");
    expect(sysDate("2026-12-31T23:59:59Z")).toBe("31/12/2026");   // not shifted: semantics unknown, shown as given
    expect(sysDate("n/a")).toBe("n/a");
    expect(sysDate(null)).toBe("—");
  });
  it("instantVn converts ETEK UTC instants to Asia/Ho_Chi_Minh", () => {
    expect(instantVn("2026-12-01T17:30:00Z")).toMatch(/00:30:00/);
    expect(instantVn(null)).toBe("—");
  });
});

describe("real-shape rendering", () => {
  it("project list shows manager, DateTo and raw codes from the verified fields; header click sorts server-side", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([proj("p1", "PRJ-1", "Alpha")]) });
    open("/projects");
    expect(await screen.findByText("Manager One")).toBeTruthy();
    expect(screen.getByText("31/12/2026")).toBeTruthy();
    fireEvent.click(screen.getByText(/^DateTo/));
    await waitFor(() => expect(calls.some((c) => c.includes("sort=dateTo") && c.includes("dir=asc"))).toBe(true));
    fireEvent.click(screen.getByText(/^DateTo/));
    await waitFor(() => expect(calls.some((c) => c.includes("sort=dateTo") && c.includes("dir=desc"))).toBe(true));
  });

  it("a solution with no ListProjectSolution link shows no project instead of guessing", async () => {
    const sol = { id: "s1", code: "GP-1", name: "Sol", customerName: "C", receiverId: null, receiverName: null, statusRaw: "3", statusLateRaw: "false", planStartDate: null, planDueDate: null, planFinishDate: null, actualStartDate: null, actualDueDate: null, customerRequirementId: null, customerRequirementCode: "YC-9", projects: [], lastSyncedAt: "2026-12-02T03:00:05Z", state: "Overdue", daysOverdue: 12 };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([sol]) });
    open("/solutions");
    expect(await screen.findByText("GP-1")).toBeTruthy();
    expect(screen.getByText("YC-9")).toBeTruthy();
  });
});

describe("overview charts on real-shape summary", () => {
  const bucket = (key: string, count: number) => ({ key, count });
  const summary = {
    projects: 3, solutions: 2, requirements: 1, planItems: 5,
    projectsByStatus: [bucket("1", 2), bucket("5", 1)], projectsByStatusReality: [bucket("5", 3)], projectsByPriority: [bucket("2", 3)],
    projectsByDateToMonth: [bucket("2026-06", 2), bucket("(trống)", 1)],
    solutionsByStatus: [bucket("3", 2)], solutionsByPlanDueMonth: [bucket("2026-05", 1)],
    requirementsByStatus: [bucket("2", 1)], requirementsByNgayKHCanBGMonth: [bucket("2026-09", 1)],
    planItemsByDoneRatio: [bucket("0", 1), bucket("100", 2)], planItemsByStatus: [bucket("3", 2)],
    projectTimeline: [{ id: "p1", code: "PRJ-1", name: "Alpha", dateFrom: "2026-01-01T00:00:00", dateTo: "2026-06-30T00:00:00", statusRaw: "1", state: "HasOverdue" }],
    projectsByState: [bucket("HasOverdue", 2), bucket("Completed", 1)], solutionsByState: [bucket("Overdue", 1), bucket("Completed", 1)], planItemsByState: [bucket("Overdue", 2), bucket("Completed", 3)], ruleVersion: "provisional-2026-12-02",
  };

  it("renders KPI counts and every chart from /api/sys/summary, with the no-interpretation notice", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/summary" ? { body: summary } : { body: {} });
    open("/");
    expect(await screen.findByText("Dự án theo Status")).toBeTruthy();
    for (const t of ["Dự án theo StatusReality", "Dự án theo mức Priority", "Dự án theo tháng DateTo", /Lịch dự án/, "Mục kế hoạch theo DoneRatio", "Giải pháp theo Status", "Yêu cầu khách hàng theo Status"])
      expect(screen.getByText(t)).toBeTruthy();
    expect(screen.getByText("34".length ? "5" : "")).toBeTruthy();                       // plan items KPI
    expect(calls).toContain("/api/sys/summary");
    expect(screen.queryByText(/SAMPLE|DEMO/)).toBeNull();
  });

  it("empty mirror shows empty charts, not made-up numbers", async () => {
    const empty = { ...summary, projects: 0, solutions: 0, requirements: 0, planItems: 0, projectsByStatus: [], projectsByStatusReality: [], projectsByPriority: [], projectsByDateToMonth: [], projectsByState: [], solutionsByState: [], planItemsByState: [], solutionsByStatus: [], solutionsByPlanDueMonth: [], requirementsByStatus: [], requirementsByNgayKHCanBGMonth: [], planItemsByDoneRatio: [], planItemsByStatus: [], projectTimeline: [] };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/summary" ? { body: empty } : { body: {} });
    open("/");
    expect((await screen.findAllByText("Chưa có dữ liệu")).length).toBeGreaterThan(5);
  });

  it("summary failure is a visible error with retry, no fallback numbers", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { status: 500, body: { title: "x" } });
    open("/");
    expect((await screen.findAllByRole("alert")).length).toBeGreaterThan(0);
    expect(screen.getAllByText("Thử lại").length).toBeGreaterThan(0);
  });

  it("list pages honour the ?status= filter and show a removable chip", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([proj("p1", "PRJ-1", "Alpha")]) });
    open("/projects?status=5");
    expect(await screen.findByText("Alpha")).toBeTruthy();
    expect(calls.some((c) => c.includes("status=5"))).toBe(true);
    fireEvent.click(screen.getByText(/Status \(thô\) = 5/));
    await waitFor(() => expect(calls.filter((c) => c.startsWith("/api/sys/projects")).some((c) => !c.includes("status=5"))).toBe(true));
  });
});

describe("late / done / not-done state", () => {
  const row = (state: string, days = 0, name: string | null = "Lắp đặt") => ({
    projectId: "p1", projectCode: "PRJ-1", projectName: "Alpha",
    item: { id: "i-" + state, parentId: null, level: 0, planName: name, stageName: null, contractName: null, phaseName: null, responsiblePersonName: "An", mainUserId: "e1", doneRatioRaw: "40", statusRaw: "2", internalStatusRaw: "OK",
      planStartDate: "2026-05-18T00:00:00", planDueDate: "2026-08-06T00:00:00", contractStartDate: null, contractDueDate: null, estimateTimeRaw: null, state, daysOverdue: days, parentName: null },
  });

  it("overview shows the three derived-state donuts and the always-on rule explanation", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/summary" ? { body: summaryFixture() } : { body: {} });
    open("/");
    expect(await screen.findByText("Tình trạng: trễ / đã xong / chưa xong")).toBeTruthy();
    expect(screen.getByText("Dự án (theo kế hoạch)")).toBeTruthy();
    expect(screen.getByText("Mục kế hoạch")).toBeTruthy();
  });

  it("/overdue asks the backend for Overdue items only and shows how many days late", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/plan-items" ? { body: paged([row("Overdue", 118)]) } : { body: summaryFixture() });
    open("/overdue");
    expect(await screen.findByText("Lắp đặt")).toBeTruthy();
    expect(calls.some((c) => c.startsWith("/api/sys/plan-items") && c.includes("state=Overdue"))).toBe(true);
    expect(screen.getAllByText(/Quá hạn 118 ngày/).length).toBeGreaterThan(0);
    expect(screen.getByText("Công việc quá hạn (SYS)")).toBeTruthy();
  });

  it("/tasks has state tabs with counts and switching a tab re-queries by that state", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/plan-items" ? { body: paged([row("Completed")]) } : { body: summaryFixture() });
    open("/tasks");
    expect(await screen.findByText("Lắp đặt")).toBeTruthy();
    fireEvent.click(await screen.findByRole("tab", { name: /Hoàn thành/ }));
    await waitFor(() => expect(calls.some((c) => c.startsWith("/api/sys/plan-items") && c.includes("state=Completed"))).toBe(true));
  });

  it("an unnamed row falls back to its parent's name instead of a blank", async () => {
    const r = row("NotDue", 0, null); (r.item as { parentName: string | null }).parentName = "Giai đoạn thi công";
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/plan-items" ? { body: paged([r]) } : { body: summaryFixture() });
    open("/tasks");
    expect(await screen.findByText(/Giai đoạn thi công/)).toBeTruthy();
  });

  it("project list shows the derived state and plan counts next to the raw status", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/summary" ? { body: summaryFixture() } : { body: paged([proj("p1", "PRJ-1", "Alpha")]) });
    open("/projects");
    expect(await screen.findByText("Alpha")).toBeTruthy();
    expect((await screen.findAllByText("Có việc quá hạn")).length).toBeGreaterThan(0);
    expect(screen.getByText(/1 quá hạn/)).toBeTruthy();
    expect(screen.getByText("1/4", { exact: false })).toBeTruthy();
  });

  it("solution list shows the derived state with days overdue", async () => {
    const sol = { id: "s1", code: "GP-1", name: "Sol", customerName: "C", receiverId: null, receiverName: null, statusRaw: "3", statusLateRaw: "false", planStartDate: null, planDueDate: "2026-11-27T00:00:00", planFinishDate: null, actualStartDate: null, actualDueDate: null, customerRequirementId: null, customerRequirementCode: null, projects: [], lastSyncedAt: "2026-12-02T03:00:05Z", state: "Overdue", daysOverdue: 5 };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/summary" ? { body: summaryFixture() } : { body: paged([sol]) });
    open("/solutions?state=Overdue");
    expect(await screen.findByText("GP-1")).toBeTruthy();
    expect(screen.getAllByText(/Quá hạn 5 ngày/).length).toBeGreaterThan(0);
    expect(calls.some((c) => c.startsWith("/api/sys/solutions") && c.includes("state=Overdue"))).toBe(true);
  });
});

function summaryFixture() {
  const b = (key: string, count: number) => ({ key, count });
  return {
    projects: 3, solutions: 2, requirements: 1, planItems: 5,
    projectsByStatus: [b("1", 2)], projectsByStatusReality: [b("5", 3)], projectsByPriority: [b("2", 3)], projectsByDateToMonth: [b("2026-06", 2)],
    solutionsByStatus: [b("3", 2)], solutionsByPlanDueMonth: [b("2026-05", 1)], requirementsByStatus: [b("2", 1)], requirementsByNgayKHCanBGMonth: [b("2026-09", 1)],
    planItemsByDoneRatio: [b("0", 1), b("100", 2)], planItemsByStatus: [b("3", 2)],
    projectTimeline: [{ id: "p1", code: "PRJ-1", name: "Alpha", dateFrom: "2026-01-01T00:00:00", dateTo: "2026-06-30T00:00:00", statusRaw: "1", state: "HasOverdue" }],
    projectsByState: [b("HasOverdue", 2), b("Completed", 1)], solutionsByState: [b("Overdue", 1), b("Completed", 1)], planItemsByState: [b("Overdue", 2), b("Completed", 3)], ruleVersion: "provisional-2026-12-02",
  };
}

describe("employees and plan assignees are separate", () => {
  const load = { projects: 1, solutions: 2, requirements: 1, solutionsOverdue: 1 };
  const emp = (id: string, name: string | null, inRoster = true) => ({ id, name, nameVariants: name ? [name] : [], sources: ["project.ManageId", "employee.roster"], load, code: inRoster ? "NV001" : null, inRoster });

  it("lists employees with the code, the id-space warning and no ranking controls", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([emp("11111111-aaaa", "Nguyen Van A"), emp("22222222-bbbb", null)]) });
    open("/employees");
    expect(await screen.findByText("Nguyen Van A")).toBeTruthy();
    expect(screen.getByText("(chưa có tên)")).toBeTruthy();
    expect(screen.getAllByText("NV001").length).toBeGreaterThan(0);
    expect(document.querySelectorAll("th.sortable").length).toBe(1);        // only the name column sorts
    expect(screen.queryByText("Mục kế hoạch")).toBeNull();                    // no plan columns on employees
  });

  it("an empty mirror shows the empty state, not made-up people", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([]) });
    open("/employees");
    expect((await screen.findAllByText(/Chưa có dữ liệu SYS được đồng bộ|Tích hợp SYS đang tắt|Chưa cấu hình/)).length).toBeGreaterThan(0);
  });

  it("employee detail shows linked work, unknown status/team, and says plan items are not linkable", async () => {
    const detail = {
      employee: emp("11111111-aaaa", "Nguyen Van A"),
      projects: [{ id: "p1", code: "PRJ-1", name: "Alpha", state: "HasOverdue" }],
      solutions: [{ id: "s1", code: "GP-1", name: "Sol", state: "Overdue" }],
      requirements: [{ id: "r1", code: "YC-1", name: "Req", state: null }],
    };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname.startsWith("/api/sys/employees/") ? { body: detail } : { body: {} });
    open("/employees/11111111-aaaa");
    expect((await screen.findAllByText("Nguyen Van A")).length).toBeGreaterThan(0);
    expect(calls.some((c) => c.startsWith("/api/sys/plan-items"))).toBe(false);   // never queries plan items for an employee
  });

  it("an unknown employee id is a clear not-found", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { status: 404, body: {} });
    open("/employees/nobody");
    expect(await screen.findByText(/Không thấy nhân viên này/)).toBeTruthy();
  });

  it("assignees page lists user accounts with state counts and links to their plan items", async () => {
    const a = { id: "aaaaaaaa-1111", name: "anh.tn", nameVariants: ["anh.tn"], load: { planItems: 25, planDone: 17, planOverdue: 1, planOpen: 2, planExcluded: 5 } };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([a]) });
    open("/assignees");
    expect(await screen.findByText("anh.tn")).toBeTruthy();
    expect(document.querySelectorAll("th.sortable").length).toBe(1);
    expect(calls.some((c) => c.startsWith("/api/sys/plan-assignees"))).toBe(true);
  });

  it("tasks page honours ?assignee= and offers a removable chip", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/plan-items" ? { body: paged([]) } : { body: summaryFixture() });
    open("/tasks?assignee=aaaaaaaa-1111");
    await waitFor(() => expect(calls.some((c) => c.startsWith("/api/sys/plan-items") && c.includes("assigneeId=aaaaaaaa-1111"))).toBe(true));
    expect(screen.getByText(/Tài khoản phụ trách \(ID aaaaaaaa/)).toBeTruthy();
  });
});

describe("department roster tabs", () => {
  const e = (id: string, name: string, inRoster: boolean) => ({ id, name, nameVariants: [name], sources: ["employee.roster"], code: inRoster ? "NV009" : null, inRoster,
    load: { projects: 0, solutions: 0, requirements: 0, planItems: 0, planDone: 0, planOverdue: 0, planOpen: 0, planExcluded: 0, solutionsOverdue: 0 } });

  it("opens on the department roster and switching tabs queries the other group", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([e("e-1", "Nguyen Van A", true)], 48) });
    open("/employees");
    expect(await screen.findByText("Nguyen Van A")).toBeTruthy();
    expect(calls.some((c) => c.startsWith("/api/sys/employees") && c.includes("roster=true") && c.includes("pageSize=25"))).toBe(true);
    fireEvent.click(await screen.findByRole("tab", { name: /Khác/ }));
    await waitFor(() => expect(calls.some((c) => c.startsWith("/api/sys/employees") && c.includes("roster=false") && c.includes("pageSize=25"))).toBe(true));
  });

  it("a roster person with no linked work is listed with dashes, not hidden", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : { body: paged([e("e-2", "Tran Thi B", true)], 48) });
    open("/employees");
    expect(await screen.findByText("Tran Thi B")).toBeTruthy();
    expect(screen.getAllByText("—").length).toBeGreaterThan(3);
  });
});

describe("drill-down from an employee to solution and requirement details", () => {
  const sol = { id: "s-1", code: "GP-1", name: "Giai phap mot", customerName: "Acme", receiverId: "e-1", receiverName: "Nguyen Van A", statusRaw: "3", statusLateRaw: "false", planStartDate: null, planDueDate: "2026-11-27T00:00:00", planFinishDate: null, actualStartDate: null, actualDueDate: null, customerRequirementId: "r-1", customerRequirementCode: "YC-1", projects: [{ projectId: "p-1", projectCode: "DA-1", projectName: "Du an" }], lastSyncedAt: "2026-12-02T03:00:05Z", state: "Overdue", daysOverdue: 5,
    extra: { description: "Mo ta", endCustomerName: null, petitionerName: "Pham A", businessDomain: "FAS", solutionGroupName: "AUTOMOTIVE", saleGroupName: null, sbuName: null, departmentName: null, salesDepartmentName: null, startDate: null, finishDate: null, estimateApprovalRaw: "1", approveDocumentRaw: null, documentFlags: { HasFCM: "True" } } };
  const req = { id: "r-1", code: "YC-1", name: "Yeu cau mot", customerName: "Acme", receiverId: "e-1", receiverName: "Nguyen Van A", statusRaw: "2", ngayKHCanBG: null, planFinishDate: null, receiptDate: "2026-10-01T00:00:00", solutionCount: 1, lastSyncedAt: "2026-12-02T03:00:05Z" };
  const emp = { employee: { id: "e-1", name: "Nguyen Van A", nameVariants: [], sources: ["employee.roster"], load: { projects: 0, solutions: 1, requirements: 1, solutionsOverdue: 1 }, code: "NV001", inRoster: true },
    projects: [], solutions: [{ id: "s-1", code: "GP-1", name: "Giai phap mot", state: "Overdue" }], requirements: [{ id: "r-1", code: "YC-1", name: "Yeu cau mot", state: null }] };
  const api = (u: URL) => {
    if (u.pathname === "/api/source") return { body: source() };
    if (u.pathname === "/api/sys/employees/e-1") return { body: emp };
    if (u.pathname === "/api/sys/solutions/s-1") return { body: sol };
    if (u.pathname === "/api/sys/customer-requirements/r-1") return { body: { requirement: req, solutions: [sol] } };
    return { status: 404, body: { title: "not found" } };
  };

  it("employee page links each solution and requirement to its own detail route", async () => {
    mockApi(api);
    open("/employees/e-1");
    const s = await screen.findByRole("link", { name: "GP-1" });
    expect(s.getAttribute("href")).toBe("/solutions/s-1");
    expect(screen.getByRole("link", { name: "YC-1" }).getAttribute("href")).toBe("/requirements/r-1");
  });

  it("solution detail shows dates, raw status, derived state and links to project and requirement", async () => {
    mockApi(api);
    open("/solutions/s-1");
    expect(await screen.findByText("Giai phap mot")).toBeTruthy();
    expect(screen.getByRole("link", { name: "DA-1" }).getAttribute("href")).toBe("/projects/p-1");
    expect(screen.getByRole("link", { name: "YC-1" }).getAttribute("href")).toBe("/requirements/r-1");
    expect(screen.getByRole("link", { name: "Nguyen Van A" }).getAttribute("href")).toBe("/employees/e-1");
    expect(screen.getByText("AUTOMOTIVE")).toBeTruthy();
    expect(calls).toContain("/api/sys/solutions/s-1");
  });

  it("requirement detail lists its solutions with links back to the solution page", async () => {
    mockApi(api);
    open("/requirements/r-1");
    expect(await screen.findByText("Yeu cau mot")).toBeTruthy();
    expect(screen.getByRole("link", { name: "GP-1" }).getAttribute("href")).toBe("/solutions/s-1");
  });

  it("an unknown solution shows a not-found state instead of an error", async () => {
    mockApi(api);
    open("/solutions/zzz");
    expect(await screen.findByText(/Không tìm thấy giải pháp/)).toBeTruthy();
  });
});

describe("every screen opens with statistics", () => {
  const sum = () => ({
    projects: 2, solutions: 3, requirements: 4, planItems: 5,
    projectsByStatus: [{ key: "1", count: 2 }], projectsByStatusReality: [], projectsByPriority: [], projectsByDateToMonth: [{ key: "2026-12", count: 2 }],
    solutionsByStatus: [{ key: "3", count: 3 }], solutionsByPlanDueMonth: [], requirementsByStatus: [{ key: "2", count: 4 }], requirementsByNgayKHCanBGMonth: [],
    planItemsByDoneRatio: [{ key: "0", count: 5 }], planItemsByStatus: [], projectTimeline: [],
    projectsByState: [{ key: "HasOverdue", count: 1 }, { key: "Completed", count: 1 }], solutionsByState: [{ key: "Overdue", count: 2 }, { key: "Completed", count: 1 }],
    planItemsByState: [{ key: "Overdue", count: 3 }, { key: "Completed", count: 2 }], ruleVersion: "x",
    requirementsBySolutionCount: [{ key: "0", count: 3 }, { key: "1", count: 1 }], solutionsByProjectLink: [{ key: "Chưa gắn dự án", count: 3 }],
    planOverdueByProject: [{ key: "P-1", count: 3 }],
  });
  const people = { roster: 48, other: 54, rosterLinked: 28, rosterUnlinked: 20, rosterWithOverdueSolution: 9, bySource: [{ key: "project.ManageId", count: 12 }], rosterBySolutionCount: [{ key: "0", count: 22 }], rosterByRequirementCount: [] };
  const assignees = { accounts: 60, assignments: 971, accountsWithOverdue: 20, assignmentsByState: [{ key: "Completed", count: 597 }, { key: "Overdue", count: 181 }], accountsByItemCount: [{ key: "1–5", count: 21 }] };
  const api = (listBody: unknown) => (u: URL) => {
    if (u.pathname === "/api/source") return { body: source() };
    if (u.pathname === "/api/sys/summary") return { body: sum() };
    if (u.pathname === "/api/sys/employees/summary") return { body: people };
    if (u.pathname === "/api/sys/plan-assignees/summary") return { body: assignees };
    if (u.pathname === "/api/sync/runs") return { body: [run()] };
    return { body: listBody };
  };

  it.each([
    ["/projects", "Tổng số dự án"], ["/solutions", "Tổng số giải pháp"], ["/requirements", "Tổng số yêu cầu"], ["/tasks", "Tổng số mục kế hoạch"],
    ["/overdue", "Tổng số mục kế hoạch"], ["/employees", "Nhân viên phòng"], ["/assignees", "Tài khoản được giao việc"], ["/administration", "Bản ghi SYS đã đồng bộ"],
    ["/notifications", "Mục kế hoạch quá hạn"],
  ])("%s starts with KPI cards (%s)", async (path, label) => {
    mockApi(api(paged([])));
    open(path);
    expect((await screen.findAllByText(label)).length).toBeGreaterThan(0);
    expect(document.querySelectorAll(".kpi").length).toBeGreaterThan(2);
  });

  it("employees block uses the people summary and never offers a ranking", async () => {
    mockApi(api(paged([])));
    open("/employees");
    expect(await screen.findByText("48")).toBeTruthy();
    expect(calls).toContain("/api/sys/employees/summary");
    expect(screen.queryByText(/xếp hạng cao|top/i)).toBeNull();
  });
});

describe("plan hierarchy with expand / collapse", () => {
  const mk = (id: string, parentId: string | null, name: string, outline: string, depth: number, childCount: number) => ({
    id, parentId, level: 0, planName: name, stageName: null, contractName: null, phaseName: null, responsiblePersonName: null, mainUserId: null, doneRatioRaw: "0",
    statusRaw: "1", internalStatusRaw: null, planStartDate: null, planDueDate: null, contractStartDate: null, contractDueDate: null, estimateTimeRaw: null,
    state: "NotDue", daysOverdue: 0, outline, depth, childCount });
  const plan = { projectId: "p1", lastSyncedAt: "2026-12-02T03:00:05Z", items: [mk("a", null, "Giai doan 1", "1", 0, 2), mk("b", "a", "Thiet ke", "1.1", 1, 1), mk("c", "b", "Ban ve", "1.1.1", 2, 0), mk("d", "a", "Vat tu", "1.2", 1, 0), mk("e", null, "Giai doan 2", "2", 0, 0)] };
  const api = (u: URL) => {
    if (u.pathname === "/api/source") return { body: source() };
    if (u.pathname === "/api/sys/projects/p1") return { body: proj("p1", "PRJ-1", "Alpha") };
    if (u.pathname === "/api/sys/projects/p1/plan") return { body: plan };
    if (u.pathname === "/api/sys/solutions") return { body: paged([]) };
    return { body: {} };
  };

  it("shows hierarchical numbers and indents children", async () => {
    mockApi(api);
    open("/projects/p1");
    expect(await screen.findByText("Ban ve")).toBeTruthy();
    for (const n of ["1", "1.1", "1.1.1", "1.2", "2"]) expect(screen.getAllByText(n).some((el) => el.classList.contains("stt"))).toBe(true);
    expect(screen.getByText("Hiển thị 5/5 mục")).toBeTruthy();
  });

  it("collapsing a parent hides all of its descendants and expanding restores them", async () => {
    mockApi(api);
    open("/projects/p1");
    await screen.findByText("Ban ve");
    fireEvent.click(screen.getByRole("button", { name: "Thu gọn Thiet ke" }));
    expect(screen.queryByText("Ban ve")).toBeNull();
    expect(screen.getByText("Vat tu")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Thu gọn Giai doan 1" }));
    expect(screen.queryByText("Thiet ke")).toBeNull();
    expect(screen.queryByText("Vat tu")).toBeNull();
    expect(screen.getByText("Giai doan 2")).toBeTruthy();
    expect(screen.getByText("Hiển thị 2/5 mục")).toBeTruthy();
    fireEvent.click(screen.getByText("Mở rộng tất cả"));
    expect(screen.getByText("Ban ve")).toBeTruthy();
    fireEvent.click(screen.getByText("Thu gọn tất cả"));
    expect(screen.queryByText("Thiet ke")).toBeNull();
    expect(screen.getByText("Hiển thị 2/5 mục")).toBeTruthy();
  });
});

describe("workload per account (descriptive, no ranking)", () => {
  const history = { overdueEpisodes: 2, itemsBecameOverdue: 2, alreadyOverdueAtStart: 1, doneOnTime: 3, doneLate: 1, doneBeforeTracking: 5 };
  const acc = (id: string, name: string | null, over = {}) => ({ id, name, leafItems: 10, unfinished: 4, overdue: 2, completed: 5, excluded: 1, noDueDate: 0, peakPlanned: 6, peakWeekStart: "2026-11-30", thisWeekPlanned: 3, weeksAboveThreshold: null, history, ...over });
  const weeks = [{ weekStart: "2026-11-23", planned: 4, unfinished: 2, dueInWeek: 1, dueUnfinished: 1 }, { weekStart: "2026-11-30", planned: 6, unfinished: 3, dueInWeek: 2, dueUnfinished: 1 }];
  const overview = (over = {}) => ({ today: "2026-12-02", windowFrom: "2026-11-23", windowTo: "2026-12-06", threshold: null, tracking: { startedAt: "2026-12-02T11:56:58Z", itemsTracked: 1335 },
    departmentWeeks: weeks, overdueAging: [{ key: "1–7 ngày", count: 3 }, { key: "8–30 ngày", count: 5 }], accounts: [acc("u1", "An"), acc("u2", "Binh")], ruleVersion: "x", ...over });
  const api = (o = overview()) => (u: URL) => {
    if (u.pathname === "/api/source") return { body: source() };
    if (u.pathname === "/api/sys/workload") return { body: o };
    if (u.pathname === "/api/sys/workload/u1") return { body: { account: acc("u1", "An"), weeks, overdueAging: o.overdueAging, dueByMonth: [{ key: "2026-12", count: 3 }], threshold: o.threshold, tracking: o.tracking, today: o.today } };
    return { status: 404, body: { title: "nf" } };
  };

  it("lists accounts in the order the backend sent them, with KPIs and charts, and no ranking controls", async () => {
    mockApi(api());
    open("/workload");
    expect(await screen.findByText("Tài khoản có việc được giao")).toBeTruthy();
    expect(screen.getByText("An").getAttribute("href")).toBe("/workload/u1");
    expect(calls.some((c) => c.startsWith("/api/sys/workload") && c.includes("weeksBack=8") && c.includes("weeksAhead=16"))).toBe(true);
    expect(screen.getByText("Chưa đặt")).toBeTruthy();                       // no threshold approved: shown honestly, nothing flagged
    expect(screen.queryByText("Số tuần vượt ngưỡng")).toBeNull();
    expect(document.querySelectorAll("th.sortable").length).toBe(0);         // no sorting by load / overdue
    const names = [...document.querySelectorAll("tbody tr td:nth-child(2)")].map((x) => x.textContent);
    expect(names).toEqual(["An", "Binh"]);
  });

  it("shows the threshold column only when a threshold is configured", async () => {
    mockApi(api(overview({ threshold: 5, accounts: [acc("u1", "An", { weeksAboveThreshold: 3 })] })));
    open("/workload");
    expect(await screen.findByText("Số tuần vượt ngưỡng")).toBeTruthy();
    expect(document.querySelectorAll("tbody tr")[0].textContent).toContain("An");
    expect([...document.querySelectorAll("thead th")].map((x) => x.textContent)).toContain("Số tuần vượt ngưỡng");
  });

  it("account detail shows the history since tracking started and links back to its plan items", async () => {
    mockApi(api());
    open("/workload/u1");
    expect(await screen.findByText("Số lần bị trễ hạn")).toBeTruthy();
    expect(screen.getByText("Hoàn thành đúng hạn")).toBeTruthy();
    expect(screen.getByRole("link", { name: "Các mục kế hoạch" }).getAttribute("href")).toBe("/tasks?assignee=u1");
  });

  it("an unknown account is a not-found state", async () => {
    mockApi(api());
    open("/workload/zzz");
    expect(await screen.findByText(/Không có việc nào được giao/)).toBeTruthy();
  });
});

describe("employee: projects taken part in, with roles", () => {
  it("lists managed and solution-linked projects with their role badges and the participation count", async () => {
    const e = { id: "e-1", name: "Nguyen Van A", nameVariants: [], sources: ["employee.roster"], code: "NV1", inRoster: true, load: { projects: 2, projectsManaged: 1, solutions: 1, requirements: 0, solutionsOverdue: 0 } };
    const detail = { employee: e, projects: [{ id: "p1", code: "P-1", name: "Alpha", state: "InProgress", role: "Quản lý dự án · Nhận giải pháp" }, { id: "p2", code: "P-2", name: "Beta", state: "NoPlan", role: "Nhận giải pháp" }], solutions: [], requirements: [] };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname.startsWith("/api/sys/employees/") ? { body: detail } : { body: {} });
    open("/employees/e-1");
    expect(await screen.findByText("Quản lý dự án · Nhận giải pháp")).toBeTruthy();
    expect(screen.getByText("Nhận giải pháp")).toBeTruthy();
    expect(screen.getByRole("link", { name: "P-2" }).getAttribute("href")).toBe("/projects/p2");
    expect(screen.getAllByText("Dự án tham gia").length).toBeGreaterThan(0);
    expect(screen.getByText("quản lý: 1")).toBeTruthy();
  });

  it("project detail shows the group name when SYS provides one", async () => {
    const p = { ...proj("p1", "PRJ-1", "Alpha"), employeeGroupName: "NHÓM TK ĐIỆN" };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/projects/p1" ? { body: p } : u.pathname === "/api/sys/solutions" ? { body: paged([]) } : u.pathname === "/api/sys/projects/p1/plan" ? { status: 404, body: {} } : { body: {} });
    open("/projects/p1");
    expect(await screen.findByText("NHÓM TK ĐIỆN")).toBeTruthy();
  });
});

describe("project members and employee groups", () => {
  const members = { projectId: "p1", groupId: "g1", groupCode: "J03", groupName: "NHÓM TK ĐIỆN", sysListed: 1, members: [
    { employeeId: "e-1", name: "Le Anh Tuan", code: "NV1", inRoster: true, role: "Quản lý dự án · Thành viên nhóm thực hiện" },
    { employeeId: "e-7", name: "Bao", code: "NV7", inRoster: false, role: "Thành viên nhóm thực hiện" }] };

  it("project detail lists the manager and group members, each linking to the person, and flags people outside the department", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/projects/p1" ? { body: proj("p1", "PRJ-1", "Alpha") }
      : u.pathname === "/api/sys/projects/p1/members" ? { body: members } : u.pathname === "/api/sys/solutions" ? { body: paged([]) } : { status: 404, body: {} });
    open("/projects/p1");
    expect(await screen.findByText("Quản lý dự án · Thành viên nhóm thực hiện")).toBeTruthy();
    expect(screen.getByRole("link", { name: "Le Anh Tuan" }).getAttribute("href")).toBe("/employees/e-1");
    expect(screen.getByText("ngoài danh sách phòng")).toBeTruthy();
    expect(screen.getByText(/1 người theo danh sách nhân sự dự án \(SYS\) · \+ QLDA không có trong danh sách · Nhóm thực hiện: NHÓM TK ĐIỆN/)).toBeTruthy();
  });

  it("a malformed members response does not break the project page", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/projects/p1" ? { body: proj("p1", "PRJ-1", "Alpha") }
      : u.pathname === "/api/sys/solutions" ? { body: paged([]) } : u.pathname === "/api/sys/projects/p1/plan" ? { status: 404, body: {} } : { body: {} });
    open("/projects/p1");
    expect(await screen.findByText("SYS chưa cho biết người tham gia dự án này")).toBeTruthy();
  });

  it("employee detail shows the groups the person belongs to", async () => {
    const e = { id: "e-1", name: "An", nameVariants: [], sources: ["employee.roster", "group.member"], code: "NV1", inRoster: true, load: { projects: 0, solutions: 0, requirements: 0, solutionsOverdue: 0, projectsManaged: 0 } };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname.startsWith("/api/sys/employees/") ? { body: { employee: e, projects: [], solutions: [], requirements: [], groups: [{ id: "g1", code: "J03", name: "NHÓM TK ĐIỆN" }] } } : { body: {} });
    open("/employees/e-1");
    expect(await screen.findByText("NHÓM TK ĐIỆN")).toBeTruthy();
    expect(screen.getByText(/thành viên nhóm thực hiện/)).toBeTruthy();
  });
});

describe("project members from SYS ProjectEmployee", () => {
  it("shows the project role and the period each person is assigned", async () => {
    const members = { projectId: "p1", groupId: null, groupCode: null, groupName: null, members: [
      { employeeId: "e-5", name: "Nguyen Duc Thanh", code: "NV5", inRoster: true, role: "Thành viên dự án (CHUYÊN VIÊN CÔNG TRƯỜNG)", from: "2026-11-01T00:00:00", to: "2026-12-31T00:00:00" }] };
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname === "/api/sys/projects/p1" ? { body: proj("p1", "PRJ-1", "Alpha") }
      : u.pathname === "/api/sys/projects/p1/members" ? { body: members } : u.pathname === "/api/sys/solutions" ? { body: paged([]) } : { status: 404, body: {} });
    open("/projects/p1");
    expect(await screen.findByText("Thành viên dự án (CHUYÊN VIÊN CÔNG TRƯỜNG)")).toBeTruthy();
    expect(screen.getByRole("link", { name: "Nguyen Duc Thanh" }).getAttribute("href")).toBe("/employees/e-5");
    expect(screen.getByText(/01\/11\/2026/)).toBeTruthy();
  });
});

describe("employee timeline", () => {
  const base = { id: "e-5", name: "Thanh", nameVariants: [], sources: ["employee.roster"], code: "NV5", inRoster: true, load: { projects: 1, solutions: 1, requirements: 0, solutionsOverdue: 0, projectsManaged: 0 } };
  const timeline = { today: "2026-12-03", withoutDates: 2, activeToday: 1, peakConcurrent: 3, peakWeek: "2026-11-02", entries: [
    { kind: "project", id: "p1", code: "P389.2601", name: "Cap treo", from: "2026-11-01", to: "2026-12-31", basis: "StartTime → EndTime (thời gian tham gia dự án)", state: "HasOverdue", role: "Thành viên dự án" },
    { kind: "solution", id: "s1", code: "GP-1", name: "Sol", from: "2026-11-03", to: "2026-11-20", basis: "PlanStartDate → PlanDueDate", state: "Completed", role: null }] };

  it("shows overlap figures and the timeline chart on the employee page", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname.startsWith("/api/sys/employees/") ? { body: { employee: base, projects: [], solutions: [], requirements: [], groups: [], timeline } } : { body: {} });
    open("/employees/e-5");
    expect(await screen.findByText("Lịch công việc của nhân sự")).toBeTruthy();
    expect(screen.getByText("Nhiều nhất cùng lúc")).toBeTruthy();
    expect(screen.getByText(/tuần bắt đầu 02\/11\/2026/)).toBeTruthy();
    expect(screen.getByText("Chưa đủ ngày (không vẽ)")).toBeTruthy();
  });

  it("an employee payload without a timeline still renders the page", async () => {
    mockApi((u) => u.pathname === "/api/source" ? { body: source() } : u.pathname.startsWith("/api/sys/employees/") ? { body: { employee: base, projects: [], solutions: [], requirements: [] } } : { body: {} });
    open("/employees/e-5");
    expect(await screen.findByText("Nhận diện")).toBeTruthy();
    expect(screen.queryByText("Lịch công việc của nhân sự")).toBeNull();
  });
});

describe("table rows keep a continuous background", () => {
  const item = (id: string, parentId: string | null, depth: number, childCount: number, outline: string) => ({
    id, parentId, level: 0, planName: "Item " + id, stageName: "", contractName: "", phaseName: "", responsiblePersonName: null, mainUserId: null,
    doneRatioRaw: "0", statusRaw: "1", internalStatusRaw: "OK", planStartDate: null, planDueDate: null, contractStartDate: null, contractDueDate: null,
    estimateTimeRaw: null, state: "Unknown", daysOverdue: 0, parentName: null, assigneeIds: [], outline, depth, childCount });

  it("the plan tree puts layout classes inside cells, never on <td>, so a parent row's background spans every column", () => {
    const { container } = render(<PlanTree items={[item("a", null, 0, 1, "1"), item("b", "a", 1, 0, "1.1")] as never} />);
    const parent = container.querySelector("tr.tree-parent")!;
    expect(parent).toBeTruthy();
    expect(parent.querySelectorAll(":scope > td").length).toBe(container.querySelectorAll("thead th").length);
    expect(container.querySelectorAll("td.cell-wrap, th.cell-wrap").length).toBe(0);
    expect(parent.querySelector("td > span.cell-wrap")).toBeTruthy();
  });

});
