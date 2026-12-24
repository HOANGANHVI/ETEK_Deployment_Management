// @vitest-environment jsdom
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SysRoutes } from "./SysApp";
import { HrmTasksCard, parseHrmList } from "./SysHrmLinks";
import type { HrmLinkList, HrmLinkRow } from "./sysApi";

const row = (o: Partial<HrmLinkRow>): HrmLinkRow => ({ hrmEmployeeId: "1", hrmName: "Vũ Hoàng Giang", status: "Proposed", sysEmployeeId: "s-giang", sysName: "Vũ Hoàng Giang", sysCode: "NV01121", candidates: [], decidedAt: null, decidedBy: null, ...o });
const list = (items: HrmLinkRow[]): HrmLinkList => ({
  summary: { total: items.length, proposed: items.filter((i) => i.status === "Proposed").length, approved: 0, rejected: 0, ambiguous: items.filter((i) => i.status === "Ambiguous").length, unmatched: 0 }, items,
});

let posts: { path: string; body: unknown; header: string | null }[];
function mock(data: HrmLinkList) {
  posts = [];
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(String(input), "http://localhost");
    if (init?.method === "POST") {
      posts.push({ path: url.pathname, body: init.body ? JSON.parse(String(init.body)) : null, header: new Headers(init.headers).get("X-ETEK-UI") });
      return new Response(JSON.stringify(row({ status: "Approved" })), { status: 200 });
    }
    if (url.pathname === "/api/hrm/employee-links") return new Response(JSON.stringify(data), { status: 200 });
    if (url.pathname === "/api/hrm/meetings/summary") return new Response(JSON.stringify({ counts: { total: 2, upcoming: 1, past: 1, cancelled: 0 }, participants: 4, linkedParticipants: 1, lastImportedAt: "2026-12-24T04:00:00Z" }), { status: 200 });
    if (url.pathname === "/api/hrm/tasks/summary") return new Response(JSON.stringify({ counts: { total: 3, open: 1, overdue: 1, done: 1 }, assignees: 2, linkedAssignees: 1, lastImportedAt: "2026-12-24T04:00:00Z" }), { status: 200 });
    return new Response(JSON.stringify([]), { status: 200 });   // source status etc.
  }));
}
const open = () => render(<MemoryRouter initialEntries={["/hrm-links"]}><SysRoutes /></MemoryRouter>);

beforeAll(() => {
  (globalThis as unknown as { ResizeObserver: unknown }).ResizeObserver = class { observe() {} unobserve() {} disconnect() {} };
  window.scrollTo = () => {};
});
beforeEach(() => { posts = []; });
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

describe("HRM ↔ SYS employee links page", () => {
  it("parses one person per line and counts the lines it cannot read instead of guessing", () => {
    const r = parseHrmList("1610;Nguyễn Đức Tuấn\n1114\tPhan Quốc Huy\n\nkhông có id\n7,  Vũ Duy Khanh - P09 ");
    expect(r.employees).toEqual([{ id: "1610", name: "Nguyễn Đức Tuấn" }, { id: "1114", name: "Phan Quốc Huy" }, { id: "7", name: "Vũ Duy Khanh - P09" }]);
    expect(r.skipped).toBe(1);
  });

  it("reading from HRM posts once to the local import route and a 502 tells the person the token was refused", async () => {
    mock(list([]));
    const base = globalThis.fetch;
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      if (init?.method === "POST") { posts.push({ path: new URL(String(input), "http://localhost").pathname, body: null, header: new Headers(init.headers).get("X-ETEK-UI") }); return new Response("{}", { status: 502 }); }
      return base(input, init);
    }));
    open();
    fireEvent.click(await screen.findByRole("button", { name: /Đọc từ HRM/ }));
    expect(await screen.findByText(/HRM từ chối token/)).toBeTruthy();
    expect(posts.map((p) => p.path)).toEqual(["/api/hrm/employee-links/import-from-hrm"]);
  });

  it("a pasted HRM token is sent once to the local API and the box is cleared", async () => {
    mock(list([]));
    const base = globalThis.fetch;
    const status = { configured: true, source: "none", updatedAt: null, rejected: false, canSave: true };
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const path = new URL(String(input), "http://localhost").pathname;
      if (path === "/api/hrm/token") {
        if (init?.method === "PUT") { posts.push({ path, body: JSON.parse(String(init.body)), header: new Headers(init.headers).get("X-ETEK-UI") }); }
        return new Response(JSON.stringify(status), { status: 200 });
      }
      return base(input, init);
    }));
    open();
    const box = (await screen.findByLabelText("Token HRM")) as HTMLInputElement;
    fireEvent.change(box, { target: { value: "abc.def.ghi-123456" } });
    fireEvent.click(screen.getByRole("button", { name: "Lưu token" }));
    await waitFor(() => expect(posts.length).toBe(1));
    expect(posts[0]).toEqual({ path: "/api/hrm/token", body: { token: "abc.def.ghi-123456" }, header: "1" });
    await waitFor(() => expect(box.value).toBe(""));
  });

  it("reading HRM tasks posts once to the local import route and reports what was read", async () => {
    mock(list([]));
    const base = globalThis.fetch;
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const path = new URL(String(input), "http://localhost").pathname;
      if (path === "/api/hrm/tasks/import") { posts.push({ path, body: null, header: new Headers(init?.headers).get("X-ETEK-UI") }); return new Response(JSON.stringify({ pages: 2, fetched: 7, added: 5, updated: 2, complete: true, stoppedBy: null }), { status: 200 }); }
      return base(input, init);
    }));
    open();
    fireEvent.click(await screen.findByRole("button", { name: "Đọc công việc từ HRM" }));
    expect(await screen.findByText(/Đã đọc 7 việc qua 2 trang: thêm 5, cập nhật 2/)).toBeTruthy();
    expect(posts.map((p) => p.path)).toEqual(["/api/hrm/tasks/import"]);
  });

  it("reading tasks by HRM group posts once to the local route and says how many groups were read or skipped", async () => {
    mock(list([]));
    const base = globalThis.fetch;
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const path = new URL(String(input), "http://localhost").pathname;
      if (path === "/api/hrm/workspaces/import") { posts.push({ path, body: null, header: new Headers(init?.headers).get("X-ETEK-UI") }); return new Response(JSON.stringify({ workspaces: 10, withTasks: 5, skipped: 1, pages: 6, fetched: 40, added: 30, updated: 10, complete: true, stoppedBy: null }), { status: 200 }); }
      return base(input, init);
    }));
    open();
    fireEvent.click(await screen.findByRole("button", { name: "Đọc việc theo nhóm HRM" }));
    expect(await screen.findByText(/Đã đọc 10 nhóm \(5 nhóm có việc, bỏ qua 1 nhóm không có quyền\): 40 việc, thêm 30, cập nhật 10/)).toBeTruthy();
    expect(posts.map((q) => q.path)).toEqual(["/api/hrm/workspaces/import"]);
    expect(posts[0]!.header).toBe("1");
  });

  it("the employee card marks every HRM task and meeting with (HRM) and keeps them apart from SYS data", async () => {
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname;
      if (path === "/api/hrm/tasks") return new Response(JSON.stringify({ linked: true, counts: { total: 1, open: 0, overdue: 1, done: 0 }, lastImportedAt: "2026-12-24T04:00:00Z",
        items: [{ hrmTaskId: "756", code: "ETEK.TASK.1", title: "Làm báo cáo", taskType: null, statusText: "Đang thực hiện", state: "Overdue", startDate: "2026-12-20", dueDate: "2026-12-22", dueTime: "17:30", estimatedHours: 4, solutionCode: null, solutionName: null, prospectiveProjectCode: null, prospectiveProjectName: null, createdByName: null, workspaceName: "Nhóm TK1" }] }), { status: 200 });
      if (path === "/api/hrm/meetings") return new Response(JSON.stringify({ linked: true, counts: { total: 1, upcoming: 1, past: 0, cancelled: 0 }, lastImportedAt: "2026-12-24T04:00:00Z",
        items: [{ hrmMeetingId: "5050", code: "ETEK.MET.1", name: "Họp giao ban", typeName: null, statusName: "Chốt lịch", state: "Upcoming", startDate: "2099-01-01", startTime: "09:30", endDate: "2099-01-01", endTime: "10:30", durationMinutes: 60, location: null, roomName: "Phòng lớn", customerName: null, creator: null, role: null, attendanceStatus: null, memberCount: 3 }] }), { status: 200 });
      return new Response("[]", { status: 200 });
    }));
    render(<MemoryRouter><HrmTasksCard sysEmployeeId="s-1" /></MemoryRouter>);
    expect(await screen.findByText("Làm báo cáo")).toBeTruthy();
    expect(screen.getByText("Họp giao ban")).toBeTruthy();
    expect(screen.getByText("Nhóm TK1")).toBeTruthy();
    expect(document.querySelectorAll("tr.row-hrm").length).toBe(2);
    expect(screen.getAllByText("(HRM)").length).toBe(4);   // a tag on the type and on the title of each row
    fireEvent.click(screen.getByRole("tab", { name: /Lịch họp/ }));
    await waitFor(() => expect(document.querySelectorAll("tr.row-hrm").length).toBe(1));
  });

  it("clicking an HRM task opens its content read live from HRM, and a refused token is explained", async () => {
    let refuse = false; const gets: string[] = [];
    vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname; gets.push(path);
      if (path === "/api/hrm/tasks") return new Response(JSON.stringify({ linked: true, counts: { total: 1, open: 1, overdue: 0, done: 0 }, lastImportedAt: "2026-12-24T04:00:00Z",
        items: [{ hrmTaskId: "756", code: "ETEK.TASK.1", title: "Làm báo cáo", taskType: null, statusText: "Đang thực hiện", state: "Open", startDate: "2026-12-20", dueDate: "2026-12-29", dueTime: null, estimatedHours: 4, solutionCode: null, solutionName: null, prospectiveProjectCode: null, prospectiveProjectName: null, createdByName: null }] }), { status: 200 });
      if (path === "/api/hrm/meetings") return new Response(JSON.stringify({ linked: true, counts: { total: 0, upcoming: 0, past: 0, cancelled: 0 }, lastImportedAt: null, items: [] }), { status: 200 });
      if (path === "/api/hrm/tasks/756/detail") return refuse ? new Response("{}", { status: 502 })
        : new Response(JSON.stringify({ kind: "task", id: "756", code: "ETEK.TASK.1", title: "Làm báo cáo", fields: [{ label: "Người giao", value: "Tuấn" }],
          texts: [{ label: "Mô tả", text: "Khảo sát kho STU" }], lists: [{ title: "Checklist", items: ["Đếm hàng"] }] }), { status: 200 });
      return new Response("[]", { status: 200 });
    }));
    render(<MemoryRouter><HrmTasksCard sysEmployeeId="s-1" /></MemoryRouter>);
    fireEvent.click(await screen.findByText("Làm báo cáo"));
    expect(await screen.findByText("Khảo sát kho STU")).toBeTruthy();
    expect(screen.getByText("Người giao")).toBeTruthy();
    expect(screen.getByText("Đếm hàng")).toBeTruthy();
    expect(gets.filter((g) => g.endsWith("/detail")).length).toBe(1);
    fireEvent.click(screen.getAllByText("Làm báo cáo")[0]!);   // closes
    await waitFor(() => expect(screen.queryByText("Khảo sát kho STU")).toBeNull());
    refuse = true;
    fireEvent.click(screen.getAllByText("Làm báo cáo")[0]!);
    expect(await screen.findByText(/HRM từ chối token/)).toBeTruthy();
  });

  it("shows the counts and approving a proposal posts to the local API only", async () => {
    mock(list([row({})]));
    open();
    expect(await screen.findByText("Tổng nhân viên HRM")).toBeTruthy();
    expect(await screen.findByText("NV01121", { exact: false })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Duyệt" }));
    await waitFor(() => expect(posts.length).toBe(1));
    expect(posts[0]!.path).toBe("/api/hrm/employee-links/1/approve");
    expect(posts[0]!.header).toBe("1");
  });

  it("an ambiguous row needs the person to choose which SYS employee, and that choice is what gets sent", async () => {
    mock(list([row({ hrmEmployeeId: "2", hrmName: "Nguyễn Văn A", status: "Ambiguous", sysEmployeeId: null, sysName: null, sysCode: null,
      candidates: [{ id: "s-a1", name: "Nguyễn Văn A" }, { id: "s-a2", name: "Nguyễn Văn A" }] })]));
    open();
    fireEvent.click(await screen.findByRole("tab", { name: /Trùng tên, cần chọn/ }));
    const select = await screen.findByLabelText(/Chọn nhân viên SYS/);
    fireEvent.change(select, { target: { value: "s-a2" } });
    fireEvent.click(screen.getByRole("button", { name: "Duyệt người này" }));
    await waitFor(() => expect(posts.length).toBe(1));
    expect(posts[0]!.path).toBe("/api/hrm/employee-links/2/approve");
    expect(posts[0]!.body).toEqual({ sysEmployeeId: "s-a2" });
  });

  it("shows an empty state that tells where to start when nothing was imported", async () => {
    mock(list([]));
    open();
    expect(await screen.findByText("Chưa có nhân viên HRM nào")).toBeTruthy();
  });
});
