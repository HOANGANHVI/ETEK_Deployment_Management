# 03 – DECISION LOG

| ID | Decision | State |
|---|---|---|
| D-001 | Chỉ Phòng Triển khai Dự án Công nghiệp và Dân sinh | APPROVED |
| D-002 | SYS là nguồn dữ liệu nghiệp vụ gốc | APPROVED |
| D-003 | Tích hợp SYS chỉ đọc, không write-back | APPROVED |
| D-004 | Trưởng phòng, Trưởng nhóm và toàn bộ nhân viên có tài khoản | APPROVED |
| D-005 | Nhân viên cập nhật tiến độ trên SYS, không cập nhật ở app mới | APPROVED |
| D-006 | Ứng dụng có database riêng | APPROVED BASELINE |
| D-007 | 8 module như Project Baseline | APPROVED |
| D-008 | Mô hình quyền: Department Head xem toàn phòng; Team Lead xem nhân viên thuộc nhóm được giao quản lý; Employee chỉ xem dữ liệu của bản thân. Phân quyền tại backend bằng ID ổn định (EmployeeId/DepartmentId/EmployeeGroupId), không suy từ tên. Nguồn mapping Team Lead↔Employee Group chưa có | APPROVED 2026-12-02 (nguồn mapping tổ chức: BLOCKED) |
| D-009 | Nguồn phân loại Công nghiệp/Dân sinh | TBD |
| D-010 | Kênh thông báo ngoài in-app | TBD |
| D-011 | Chu kỳ đồng bộ mặc định 30 phút; cấu hình được theo dataset; dataset chạy độc lập; retry giới hạn; chống chồng lấn; lưu lịch sử; không gọi SYS quá mức. (Rate limit của SYS: chưa có thông tin) | APPROVED 2026-12-02 |
| D-012 | Workday/holiday calendar | TBD |
| D-013 | Stack chính thức: React+TypeScript+Vite; ASP.NET Core .NET 10; .NET Worker; PostgreSQL; EF Core+Npgsql; Docker Compose. Giữ kiến trúc hiện tại | APPROVED 2026-12-02 |
| D-014 | Identity: abstraction hỗ trợ SSO/OIDC, tách authentication khỏi authorization, chuẩn bị mapping identity↔SYS EmployeeId; không tự tạo hệ thống tài khoản/mật khẩu nội bộ; chưa có SSO provider → tích hợp thật BLOCKED. (Hosting/backup policy: vẫn TBD) | APPROVED 2026-12-02 (SSO provider và hosting/backup: BLOCKED/TBD) |
| D-015 | Truy cập tạm thời: API đọc mặc định 401; anonymous read chỉ ở Development khi cấu hình tường minh, cấm ở Production; sync cần Admin Key, không đưa ra frontend; không thay thế authN/authZ chính thức | APPROVED 2026-12-02 |
| D-016 | Workload và hiệu quả hoàn thành: chỉ hiển thị SỐ LIỆU MÔ TẢ (không xếp hạng, không chấm điểm, không KPI chính thức; giữ 02_SCOPE/00_BASELINE). Làm trước theo TÀI KHOẢN phụ trách mục kế hoạch (chưa có ánh xạ UserId↔EmployeeId). Chỉ báo quá tải = số mục lá chạy song song theo tuần trên khoảng PlanStartDate–PlanDueDate, ngưỡng do PO đặt (Workload:PlannedConcurrentThreshold); chưa đặt ngưỡng thì không gắn nhãn. Lưu snapshot trạng thái mục kế hoạch sau mỗi lần đồng bộ (bảng plan_item_snapshot, chỉ tạo mới) để đếm số lần chuyển sang quá hạn và hoàn thành đúng hạn/muộn, tính từ ngày bắt đầu theo dõi | APPROVED 2026-12-02 |
| D-017 | Người tham gia dự án lấy từ SYS `POST ProjectEmployee/GetProjectEmployeeByProjectId?projectId={guid}` (chỉ đọc; GET trả HTTP 405; PO cung cấp URL ngày 2026-12-03; ghi nhận xác nhận bằng chat). Thêm vào allow-list đọc với projectId bắt buộc là GUID. Dataset `project_employee` (1 bản ghi/dự án, mặc định 120 phút/lần, mỗi dự án 1 lần đọc). Chỉ lưu EmployeeId, tên, mã, RoleId/RoleName, phòng ban, StartTime/EndTime, Status; KHÔNG lưu điện thoại, email, ảnh, phụ cấp (Subsidy), đánh giá (Evaluate). Vai trò hiển thị là "Thành viên dự án (RoleName)"; ý nghĩa của Status chưa xác nhận nên không dùng để lọc. Người trong danh sách này vào mục "Dự án tham gia" của nhân sự theo EmployeeId | APPROVED 2026-12-03 |
| D-018 | Người tham gia dự án = danh sách nhân sự dự án trên SYS (ProjectEmployee) + QLDA (ManageId) nếu SYS không liệt kê; số người hiển thị = số người SYS liệt kê, khớp báo cáo của ban. Thành viên nhóm thực hiện (EmployeeGroupId) KHÔNG còn được tính là người tham gia dự án (thay phần suy ra từ nhóm trước đây); nhóm chỉ hiển thị làm thông tin. Thành viên nhóm ngoài danh sách phòng không vào danh sách nhân sự. Lý do: dự án F044.2601 hiện 28 người (thêm cả nhóm NHÓM TK CƠ) trong khi SYS/ban ghi nhận 10–12 người | APPROVED 2026-12-03 (PO báo lỗi số liệu) |
| D-019 | Thay chu kỳ của D-011. Context: SYS khóa tài khoản sau 5 lần đăng nhập sai; lượng gọi định kỳ 30 phút khoảng 2.900 yêu cầu/ngày. Chọn: đồng bộ đầy đủ 1 lần/ngày lúc 06:00 (Asia/Ho_Chi_Minh); mở trang thì backend đọc lại dữ liệu của trang đó nếu cũ hơn 15 phút (chi tiết dự án chỉ đọc dự án đó); có nút Đồng bộ ngay. Thêm màn hình lưu tài khoản SYS: mật khẩu mã hóa AES-GCM trong bảng sys_credential (khóa suy ra từ Admin__ApiKey), không trả về/không ghi log; lưu cần X-Admin-Key; ưu tiên hơn .env; dừng đăng nhập sau lần bị từ chối đầu tiên (giữ qua khởi động lại), tạm dừng lưu 30 phút sau 3 lần sai. Impact: số liệu trang tổng hợp/workload có thể cũ tối đa 1 ngày. Người dùng khai khóa quản trị trên trình duyệt (chỉ giữ trong bộ nhớ), thay phần "không đưa ra frontend" của D-015 cho đến khi có SSO | APPROVED 2026-12-17 (PO duyệt trong chat) |
| D-020 | Sửa D-019/D-015: màn hình tài khoản SYS và nút Đồng bộ ngay KHÔNG cần khóa quản trị; quyền giống quyền đọc (Department Head đã đăng nhập; anonymous chỉ ở Development khi cấu hình tường minh, cấm ở Production). Khóa mã hóa mật khẩu lấy từ Credentials__Key hoặc chuỗi kết nối CSDL. Impact: ở Development, ai truy cập được trang web đều đổi được tài khoản SYS dùng đồng bộ và kích hoạt đồng bộ | APPROVED 2026-12-17 (PO yêu cầu trong chat) |

## Change procedure
Mỗi quyết định mới phải có ID, context, options, approved choice, rationale, impact, approver/date. Giữ lịch sử, không âm thầm ghi đè quyết định cũ.
