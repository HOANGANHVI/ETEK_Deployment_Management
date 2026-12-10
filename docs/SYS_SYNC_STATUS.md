# SYS SYNC STATUS

Cập nhật: 2026-12-02. **CẬP NHẬT:** đã đồng bộ đầy đủ từ SYS thật (chỉ đọc) vào **SQLite tạm** (không phải PostgreSQL): project 34 · solution 297 · customer_requirement 721 · project_plan 34 (1.335 mục), tất cả `Succeeded`, 0 trùng, 0 thiếu Id, khớp `TotalItem`. Số liệu bảng bên dưới dưới dạng "0/Chưa chạy" phản ánh trạng thái PostgreSQL (chưa có). Chi tiết: `PHASE_2_ACCEPTANCE_REPORT.md`.

| Dataset | Nguồn | Đã triển khai | Test (mock/SQLite) | Live | Bản ghi đã đồng bộ | Lần thành công gần nhất |
|---|---|---|---|---|---|---|
| `project` | SearchProject | Có | Có | Chưa chạy | 0 | — |
| `solution` | SearchSolution | Có | Có | Chưa chạy | 0 | — |
| `customer_requirement` | customer-requirement/search | Có | Có | Chưa chạy | 0 | — |
| `project_plan` | GetListPlanByProjectId | Có (PROVISIONAL `DateStart/End`) | Có | Chưa chạy | 0 | — |
| employees / plans / working time / work diary | HAR | **Không** (thiếu contract) | – | – | – | – |

## Hành vi đã kiểm chứng bằng test tự động (không phải live)
Đọc đủ trang · dừng khi nguồn bỏ qua `PageNumber` · chạm `MaxPages` ⇒ Partial · chạy lại không tạo bản ghi/revision mới · payload đổi ⇒ cập nhật + revision · bản ghi vắng mặt không bị xóa · trùng Id/thiếu Id được đếm · lỗi ở trang sau ⇒ không ghi gì · lỗi không ghi đè dữ liệu tốt · dataset lỗi không ảnh hưởng dataset khác · chưa cấu hình/tắt ⇒ Failed có mã, **không** gọi SYS · không lộ bí mật · chống chạy trùng · plan: cô lập lỗi từng dự án, dừng khi lỗi xác thực.

## Cách theo dõi
`GET /api/source` (cấu hình + trạng thái từng dataset), `GET /api/sync/runs` (lịch sử), UI: *Tổng quan nguồn* và *Đồng bộ & Quản trị*. Header luôn hiện nhãn **SYS DATA** và thời điểm đồng bộ thành công gần nhất (giờ VN); lần chạy lỗi/Partial hiển thị cảnh báo và dữ liệu "tốt gần nhất, có thể đã cũ".

## Để chạy live (khi có credentials hợp lệ)
1. Đặt biến môi trường (mục Cấu hình trong `SYS_INTEGRATION_DESIGN.md`), `SysIntegration__Enabled=true`, xác nhận `DepartmentId`/`SbuId` đúng môi trường.
2. Áp dụng migration lên PostgreSQL (script: `dotnet ef migrations script --project src/backend/src/ETEK.DeploymentManagement.Infrastructure`), hoặc `Database__MigrateOnStartup=true` ở môi trường dev.
3. Chạy một lần thủ công `POST /api/sync/run?dataset=project` (header `X-Admin-Key`) và **chụp response token/search đã làm sạch** để xác nhận 5 điểm chưa chắc trong `SYS_API_CONTRACT_AUDIT.md`.
4. Chỉ sau khi có bản ghi thật được lưu **và** API trả ra UI mới được ghi PASS cho tích hợp live.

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
