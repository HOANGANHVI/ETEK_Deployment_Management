# PHASE 1B – REAL SYS INTEGRATION REPORT

**Tình trạng: BLOCKED_ON_CREDENTIALS cho phần live. Phần mock/độc lập: hoàn thành.**
Theo mục "Stop conditions" của `05_CLAUDE_IMPLEMENTATION_TASK.md`: credentials mới chưa được cấu hình ⇒ không thử credentials của workflow, hoàn thành triển khai dựa trên mock, giữ Demo Mode, và báo **một blocker duy nhất: cần credentials SYS mới được cấp (cùng `BaseUrl`, `DepartmentId`, `SbuId` đã xác nhận)**.

**Không PASS tích hợp live**: điều kiện của spec ("SYS trả bản ghi thật, được lưu, và API ETEK trả ra UI") chưa được thỏa mãn.

## Live SYS vs mock-only
| Hạng mục | Live SYS | Mock-only (tự động) |
|---|---|---|
| Token | ✗ | ✓ (30 test client) |
| SearchProject / SearchSolution / customer-requirement / GetListPlanByProjectId | ✗ | ✓ |
| Persist + upsert + API đọc | ✗ (không có dữ liệu thật) | ✓ (SQLite + WebApplicationFactory) |
| Hiển thị UI | ✗ | ✓ (fetch giả; Edge headless chụp trạng thái lỗi/PARTIAL) |

## Bản ghi thật đã đồng bộ: 0 · Lần đồng bộ gần nhất: không có

## Nguồn dữ liệu theo màn hình (chế độ `sys`)
| Màn hình | Nguồn | Ghi chú |
|---|---|---|
| Tổng quan nguồn | ETEK `/api/source` | cấu hình + trạng thái từng dataset |
| Dự án (+ chi tiết, kế hoạch) | SYS mirror (`project`, `project_plan`, `solution`) | rỗng/lỗi hiển thị trung thực |
| Giải pháp | SYS mirror (`solution`) | |
| Yêu cầu khách hàng | SYS mirror (`customer_requirement`) | |
| Đồng bộ & Quản trị | `/api/sync/runs` | không có nút kích hoạt (admin key không ở frontend) |
| Nhân sự, Task, Quá hạn, Workload/Work Diary, Báo cáo, Thông báo | **không có** – PARTIAL | thiếu request contract / ngữ nghĩa |
| (chế độ `demo`) 10 màn hình | dữ liệu mẫu | không đổi, tách biệt hoàn toàn |

## Trường chưa giải quyết · Quy tắc tạm thời
Xem `SYS_API_CONTRACT_AUDIT.md` (5 điểm chưa xác nhận) và `SYS_FIELD_MAPPING.md`. Quy tắc tạm thời (PROVISIONAL): kết thúc phân trang bằng trang rỗng/ngắn/không ID mới/`MaxPages`; `DateStart/DateEnd=null`; token theo OAuth2 chuẩn; truy cập API tạm bằng 401 mặc định + admin key.

Tổng hợp đầy đủ: `FINAL_IMPLEMENTATION_REPORT.md`.

## CẬP NHẬT – Live probe có giới hạn (2026-12-02, đã được Product Owner cho phép, chỉ đọc)
Môi trường: host `api.sys.etek.com.vn`; tài khoản `tuan.nd` (credentials chỉ ở biến môi trường của tiến trình, không lưu file/log/báo cáo). Probe tạm nằm ngoài repo, chỉ in số lượng và tên trường.
| Endpoint | Kết quả live | Quan sát |
|---|---|---|
| `/token` | **HTTP 200, 1 lần gọi** | **Không cần `client_secret`** (client đã chuyển sang tùy chọn). Response: `access_token`, `token_type`, `expires_in`=604799 (~7 ngày), `.issued`, `.expires` và thông tin tài khoản (`departmentId`, `sbuId`, `employeeId`, …) |
| SearchProject | 200 · trang 1: 5 bản ghi · `TotalItem`=**34** | 83 trường, cả 5 có `Id`; `PageNumber` được tôn trọng (trang 2: 5 bản ghi, trùng 0) |
| SearchSolution | 200 · 5 bản ghi · `TotalItem`=**297** | 120 trường, có `Id`, `ProjectId` |
| customer-requirement/search | 200 · 5 bản ghi · `TotalItem`=**721** | 135 trường, có `Id` |
| GetListPlanByProjectId (1 dự án) | 200 · **8** mục · envelope `listResult` (chữ thường) | Có `Id`, `ParentId`, `PlanStartDate`, `PlanDueDate`, `ContractStartDate/DueDate`, `DoneRatio`, `Status`, `InternalStatus`, `EstimateTime`, `ProjectId` |
- **Phòng/SBU:** `departmentId` và `sbuId` trong token **khớp** DepartmentId/SbuId đã chụp từ workflow; `departmentName` = PHÒNG TRIỂN KHAI DỰ ÁN CÔNG NGHIỆP VÀ DÂN SINH, `sbuName` = KHỐI THIẾT KẾ & SẢN XUẤT.
- **Đã xác nhận:** shape token (`access_token`/`expires_in` đúng giả định); phân trang bằng `PageNumber`; envelope có `TotalItem` (có thể dùng để kiểm tra đủ bản ghi); `DateStart/DateEnd=null` được SYS chấp nhận (HTTP 200).
- **Phát hiện mới:** plan item **có `Id` và các trường ngày/`DoneRatio`** – mở đường cho Task/Quá hạn, nhưng ngữ nghĩa `Status`/`InternalStatus`/ngày vẫn chưa xác nhận; chưa áp dụng quy tắc quá hạn.
- **Chưa làm:** đồng bộ đầy đủ và lưu DB (cần PostgreSQL – chưa có chuỗi kết nối); kiểm tra UI với dữ liệu thật; các endpoint HAR vẫn thiếu request contract.
