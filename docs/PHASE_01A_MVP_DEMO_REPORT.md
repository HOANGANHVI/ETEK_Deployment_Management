# PHASE 1A – MVP Demo Report

Ngày: 2026-12-02 · Toàn bộ dữ liệu là **SAMPLE DATA** sinh cục bộ; không kết nối SYS, không backend nghiệp vụ, không DB/migration.

## 9. Hướng dẫn chạy web (dành cho Product Owner)
```bash
cd src/frontend
npm ci            # lần đầu
npm run dev -- --host 0.0.0.0
```
- URL mặc định: http://localhost:5173
- **Lưu ý môi trường kiểm thử:** cổng 5173 trên máy này đang bị một dự án khác (`wcs_build_cr058`) chiếm nên tôi không tắt nó; ETEK được chạy tại **http://localhost:5174** (`npm run dev -- --host 0.0.0.0 --port 5174`). Dev server này đã được khởi động nền và trả HTTP 200. Nếu cần đúng 5173, hãy dừng dự án kia rồi chạy lệnh trên.
- Chuyển vai trò demo ở góc phải header (Trưởng phòng / Trưởng nhóm / Nhân viên). Xóa trạng thái cục bộ: Quản trị → "Đặt lại trạng thái đã đọc".

## 1. Màn hình đã hoàn thành
Dashboard `/` · Nhân sự `/employees` + chi tiết `/employees/:id` · Dự án `/projects` + chi tiết · Giải pháp `/solutions` + chi tiết · Theo dõi công việc `/tasks` (+ Task Drawer `?task=ID`) · Công việc quá hạn `/overdue` · Workload `/workload` · Báo cáo `/reports` · Thông báo `/notifications` · Quản trị `/administration`.

## 2. Chức năng đã triển khai
- Sidebar (nhóm, icon, active, thu gọn + tooltip), Header (breadcrumb, tên trang, tìm kiếm toàn cục có dropdown, chuông + số chưa đọc, avatar, role selector demo, chip SAMPLE DATA).
- Dashboard: 7 KPI (click → danh sách đã lọc), 5 biểu đồ (status donut, project progress thực tế vs kỳ vọng, workload theo nhân sự/nhóm, completion trend tuần/tháng), 4 danh sách cảnh báo; click phần tử biểu đồ → điều hướng.
- Bảng dùng chung: sort, phân trang, Export CSV (UTF-8 BOM), trạng thái rỗng. Bộ lọc lưu trên URL (chia sẻ/deep-link được).
- Nhân sự & Dự án: chuyển Bảng/Thẻ. Chi tiết nhân sự/dự án/giải pháp. Timeline kiểu Gantt cho giải pháp.
- Task: 7 tab, 8 bộ lọc (project, solution, employee, team, status, due state, date range, search), drawer chi tiết (kế hoạch vs thực tế, timeline, work diary mẫu). Nút "Cập nhật tiến độ" **bị khóa** kèm giải thích (chỉ cập nhật trên SYS).
- Overdue: 4 KPI theo mức quá hạn, bộ lọc, bảng.
- Workload: lọc kỳ (30 ngày/tháng này/tháng trước/quý này), nhóm, nhân sự, dự án; Planned và Work Diary tách riêng; trend, phân bố utilization, theo nhân sự/nhóm/dự án, danh sách workload cao.
- Báo cáo: 4 báo cáo, lọc nhóm/dự án, Export CSV.
- Thông báo: All/Unread, đánh dấu đã đọc/tất cả, click mở đối tượng; trạng thái đọc lưu `localStorage`.
- Quản trị: thông tin app, trạng thái nguồn dữ liệu, người dùng/vai trò/nhóm demo, ConfirmDialog.
- Role demo thu hẹp phạm vi dữ liệu (Trưởng nhóm = nhóm của mình; Nhân viên = chính mình) – **chỉ mô phỏng UI, không phải bảo mật**.
- Bộ dữ liệu: 20 nhân sự, 5 nhóm, 12 dự án, 20 giải pháp, 100 công việc, 50 thông báo, ~300 nhật ký; sinh tất định (seed cố định), mốc thời gian tương đối hôm nay (Asia/Ho_Chi_Minh). Mọi KPI/bảng tính từ cùng một `Domain` nên khớp nhau.
- Quy tắc ngày: `Completed` không bao giờ quá hạn; Overdue = qua hạn kế hoạch & chưa hoàn thành; không dùng InternalStatus.

## 3. File thêm/sửa (không xóa file nào)
Thêm: `src/frontend/src/` → `shared/types`, `shared/utils/{date,domain,format,csv,workload}.ts`, `shared/mock-data/generate.ts`, `shared/api/dataService.ts` (interface `DataService` + `MockDataService`), `shared/components/{Icon,ui,DataTable,filters,links,Timeline}.tsx`, `app/providers/AppProviders.tsx`, `app/layouts/AppLayout.tsx`, `app/routes/AppRoutes.tsx`, `features/{dashboard,employees,projects,solutions,tasks,overdue,workload,reports,notifications,administration}/*`, tests (`generate.test.ts`, `csv.test.ts`, `app/smoke.test.tsx`). Báo cáo này.
Sửa: `app/App.tsx`, `styles/global.css` (viết lại), `package.json`/lockfile (thêm thư viện), `docs/DEVELOPMENT_STATUS.md` (ghi chú Phase 1A).

## 4. Thư viện bổ sung
`recharts` (biểu đồ); devDependencies `jsdom`, `@testing-library/react` (test). Không thêm UI kit; icon là SVG nội bộ.

## 5. Kết quả build
- `npm run build` (`tsc -b && vite build`): **PASS**. Cảnh báo chunk >500 kB (≈846 kB, 244 kB gzip) do recharts – chưa code-split.
- Backend `dotnet build`: **PASS** (0 warning, 0 error), không bị ảnh hưởng.

## 6. Kết quả test
`npm test`: **27/27 PASS** (3 file): bất biến dữ liệu mẫu (số lượng, tất định, tham chiếu ID, completed ≠ overdue, đủ trạng thái, có dự án hoàn thành/nguy cơ chậm, có workload cao), quy tắc due state/phân bổ giờ, CSV escaping, render **13 route** không lỗi, KPI Quá hạn Dashboard = Overdue page, lọc task + mở drawer + nút cập nhật bị khóa, role switch (Employee thấy 1 nhân sự).

## 7. Kết quả kiểm tra runtime
- Vite dev server: `/` và `/src/main.tsx` HTTP 200 (cổng 5174).
- Edge headless chụp màn hình thật: Dashboard (KPI + biểu đồ hiển thị đúng), Task Drawer, chi tiết dự án ở 900 px (tablet) – bố cục đúng. Đã sửa nhãn trục chồng nhau ở Project Progress.
- **NOT VERIFIED:** tương tác bằng chuột thật trên trình duyệt (click biểu đồ, tải file CSV thực tế, tooltip sidebar), Chrome/Firefox/Safari, màn hình < 760 px (mobile chưa là mục tiêu), test hiệu năng.

## 8. Chưa hoàn thiện / hạn chế
- Không có backend/API nghiệp vụ, auth thật, phân quyền server-side (đúng phạm vi 1A).
- Tính ngày/overdue/rollup đang chạy ở frontend cho demo; bản thật phải do backend sở hữu.
- Chưa code-split; chưa có i18n; chưa có cột tùy chọn/lưu bộ lọc theo người dùng; chưa export PDF/Excel.
- Chưa có ghi chú trạng thái tải lỗi chi tiết từng widget (chỉ lỗi toàn cục).
- Sidebar mobile (<760 px) mới ở mức cơ bản.

## 10. Quyết định UI/UX
Light theme, nền xám nhạt + một màu nhấn teal; sidebar sáng có nhóm nhãn; thẻ bo 12 px, đổ bóng nhẹ; badge màu theo ngữ nghĩa; bộ lọc trên URL để KPI deep-link; drawer cho task (giữ ngữ cảnh danh sách), trang riêng cho dự án/nhân sự/giải pháp; vạch đứng trên progress bar thể hiện kỳ vọng; mọi hành động ghi vào SYS bị khóa kèm lý do thay vì ẩn.

## 11. Cần Product Owner đánh giá
1. **Quy tắc "nguy cơ chậm" (demo):** chậm ≥15 điểm % so với kỳ vọng tuyến tính HOẶC ≥2 công việc quá hạn – cần định nghĩa chính thức.
2. **Ngưỡng workload cao 90%** và capacity 8h × ngày T2–T6 (chưa có lịch nghỉ lễ) – cần xác nhận.
3. **Tiến độ dự án/giải pháp = trung bình tiến độ task** (chưa có trọng số) – đúng ý chưa?
4. **Ưu tiên (High/Medium/Low)** hiện là trường mẫu; SYS có trường tương đương không?
5. Work Diary đang chỉ hiển thị là "giờ khai báo – chưa xác thực"; cách hiển thị Actual có ổn không?
6. Việc hiển thị chỉ số workload/quá hạn theo từng nhân sự có phù hợp nguyên tắc "không xếp hạng/đánh giá nhân viên"? (đã thêm cảnh báo trên giao diện)
7. Role "Trưởng nhóm" demo cố định là một nhóm; quan hệ quản lý thật là TBD (D-008). Chưa có phân loại Công nghiệp/Dân sinh (D-009) nên chưa hiển thị.
8. Bố cục Dashboard, mật độ thông tin, màu nhấn, tên menu tiếng Việt/Anh trộn (theo yêu cầu) – cần phản hồi.
