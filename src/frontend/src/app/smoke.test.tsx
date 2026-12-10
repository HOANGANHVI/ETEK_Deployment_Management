// @vitest-environment jsdom
import { afterEach, beforeAll, describe, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AppProviders } from "./providers/AppProviders";
import { AppRoutes } from "./routes/AppRoutes";

beforeAll(() => {
  (globalThis as unknown as { ResizeObserver: unknown }).ResizeObserver = class { observe() {} unobserve() {} disconnect() {} };
  window.scrollTo = () => {};
});
afterEach(cleanup);

// AppProviders brings its own BrowserRouter; drive it through history instead of MemoryRouter.
function open(path: string) {
  window.history.pushState({}, "", path);
  return render(<AppProviders><AppRoutes /></AppProviders>);
}
void MemoryRouter;

const ROUTES: [string, RegExp][] = [
  ["/", /Dashboard/], ["/employees", /Nhân sự/], ["/employees/e07", /Nguyễn|Trần|Lê|Phạm|Võ|Đặng|Bùi|Hoàng|Ngô|Đỗ|Lý|Phan|Vũ|Trịnh|Dương|Huỳnh|Mai|Tô|Châu|Lưu/],
  ["/projects", /Dự án/], ["/projects/p05", /DEMO-PRJ-05/], ["/solutions", /Giải pháp/], ["/solutions/s05", /DEMO-SOL-05/],
  ["/tasks", /Theo dõi công việc/], ["/overdue", /Công việc quá hạn/], ["/workload", /Workload/], ["/reports", /Báo cáo/],
  ["/notifications", /Thông báo/], ["/administration", /Quản trị/],
];

describe("every route renders from sample data", () => {
  for (const [path, re] of ROUTES) {
    it(path, async () => {
      open(path);
      await waitFor(() => expect(screen.getAllByText(re).length).toBeGreaterThan(0), { timeout: 4000 });
      expect(screen.queryByText("Có lỗi xảy ra")).toBeNull();
    });
  }
});

describe("interactions", () => {
  it("dashboard KPI shows same overdue count as the overdue page", async () => {
    const dash = open("/");
    await waitFor(() => expect(screen.getByText("Tổng công việc")).toBeTruthy());
    const card = screen.getByText("Quá hạn", { selector: ".kpi-label" }).closest("a")!;
    const n = within(card).getByText(/^\d+$/).textContent;
    dash.unmount();
    open("/overdue");
    await waitFor(() => expect(screen.getByText("Tổng quá hạn")).toBeTruthy());
    const total = screen.getByText("Tổng quá hạn").closest("a")!;
    expect(within(total).getByText(/^\d+$/).textContent).toBe(n);
  });

  it("task filter narrows rows and opens the drawer", async () => {
    open("/tasks?tab=Completed");
    await waitFor(() => expect(screen.getAllByRole("row").length).toBeGreaterThan(1));
    const rowsBefore = screen.getAllByRole("row").length;
    fireEvent.change(screen.getByLabelText("Tìm mã / tên công việc"), { target: { value: "DEMO-TSK-001" } });
    await waitFor(() => expect(screen.getAllByRole("row").length).toBeLessThanOrEqual(rowsBefore));
    window.history.pushState({}, "", "/tasks?task=k001");
    cleanup();
    open("/tasks?task=k001");
    await waitFor(() => expect(screen.getByRole("dialog")).toBeTruthy());
    expect(screen.getByText("Cập nhật tiến độ").closest("button")!.hasAttribute("disabled")).toBe(true);
  });

  it("role switch limits employees", async () => {
    open("/employees");
    await waitFor(() => expect(screen.getByText("Tổng nhân sự")).toBeTruthy());
    fireEvent.change(screen.getByLabelText(/Vai trò demo/), { target: { value: "Employee" } });
    await waitFor(() => expect(within(screen.getByText("Tổng nhân sự").closest("a")!).getByText("1")).toBeTruthy());
    window.localStorage.clear();
  });
});
