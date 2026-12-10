# SYS INTEGRATION DESIGN

## Tổng quan
```
Browser ──(chỉ /api)──▶ ETEK Api ──▶ ISysDataQueries ──▶ PostgreSQL (mirror)
                                                ▲
Worker / POST /api/sync/run ─▶ SysSyncService ──┘
                                   │ ISysReadClient (allow-list, read-only)
                                   ▼
                       SysReadClient ─▶ SysTokenProvider ─▶ SYS (/token, 4 search endpoints)
```
Frontend không bao giờ gọi SYS và không giữ credentials. Chế độ `demo`/`sys` chọn lúc build (`VITE_DATA_SOURCE`), **không** tự chuyển khi lỗi.

## Thành phần (đường dẫn)
| Thành phần | File |
|---|---|
| Hợp đồng đọc SYS (không có ghi) | `Application/Abstractions/ISysReadClient.cs` |
| HTTP client chỉ-đọc, allow-list, retry, refresh token | `Infrastructure/SysIntegration/SysReadClient.cs` |
| Body request theo contract đã chụp | `Infrastructure/SysIntegration/SysRequestBodies.cs` |
| Token (form-urlencoded, cache, khóa) | `Infrastructure/SysIntegration/SysTokenProvider.cs` |
| Cấu hình + kiểm tra thiếu (chỉ tên biến) | `Infrastructure/SysIntegration/SysIntegrationOptions.cs` |
| Đồng bộ idempotent | `Infrastructure/Sync/SysSyncService.cs` |
| Truy vấn mirror | `Infrastructure/Sync/SysDataQueries.cs` |
| Bảng & migration | `Infrastructure/Persistence/{Entities,AppDbContext}.cs`, `Migrations/…InitialSysMirror` |
| API | `Api/SysEndpoints.cs`, `Api/Program.cs` |
| Worker định kỳ | `Worker/Program.cs` |
| Quy tắc quá hạn (backend, UTC+7) | `Domain/Tasks/DueStateCalculator.cs` |

## Quyết định thiết kế
- **Mirror tổng quát**: `sys_record(dataset, sys_id, parent_sys_id, payload_json, payload_hash, first/last_seen, last_changed)` unique `(dataset, sys_id)`; `sys_record_revision` giữ mỗi payload khác nhau; `sync_run` lưu mọi lần chạy. Lý do: response chưa xác nhận ⇒ không mất trường nào; không cần migration khi bổ sung trường.
- **Upsert theo SYS Id** (trường `Id`, tên không phân biệt hoa/thường); không bao giờ join/khóa theo tên hiển thị. Bản ghi không có `Id` bị bỏ qua và **đếm** (`skippedNoId`); trùng Id trong một lần chạy bị gộp và đếm.
- **Không xóa**: bản ghi vắng mặt ở lần sau không bị xóa (không có đường code nào xóa).
- **Lỗi không ghi đè dữ liệu tốt**: lỗi ở giữa các trang ⇒ không ghi gì; giữ bản đồng bộ tốt gần nhất; UI hiển thị "có thể đã cũ" + mã lỗi.
- **Độc lập theo dataset**: `project`, `solution`, `customer_requirement`, `project_plan` chạy tách biệt; một dataset lỗi không chặn/xóa dataset khác. `project_plan` cần `project` trước (nếu chưa có ⇒ `DependencyMissing`), lỗi từng dự án được cô lập (Partial); lỗi xác thực/cấu hình thì dừng ngay, không gọi lặp.
- **Retry có giới hạn**: chỉ lỗi mạng/timeout/429/502/503/504; backoff mũ + jitter; `MaxRetries` (mặc định 3). 401 ⇒ làm mới token đúng **một** lần.
- **Không lộ bí mật**: lỗi lưu DB chỉ gồm mã + thông điệp an toàn; exception không mong đợi chỉ lưu tên kiểu; test xác nhận log/lỗi không chứa token/mật khẩu/client secret.
- **Chống chạy trùng**: khóa trong tiến trình theo dataset (lần thứ hai ⇒ `Skipped/AlreadyRunning`). **Giới hạn:** chưa có khóa phân tán khi chạy nhiều instance.
- **Múi giờ**: thời điểm lưu UTC; `DueStateCalculator` quy ngày theo UTC+7 (VN không có DST); hiển thị thời điểm đồng bộ ở UI theo `Asia/Ho_Chi_Minh`.
- **Quyền truy cập tạm thời** (chờ D-014): xem `SysEndpoints.cs`. Reads: 401 mặc định; sync: `X-Admin-Key` so sánh thời gian cố định, tắt nếu chưa đặt khóa.

## Cấu hình (biến môi trường; không có giá trị trong repo)
`SysIntegration__{BaseUrl,Enabled,ClientId,Username,Password,ClientSecret,DepartmentId,SbuId,*PageSize,MaxPages,MaxRetries,RetryBaseDelayMs}`, `Sync__IntervalMinutes`, `Access__AllowAnonymousRead`, `Admin__ApiKey`, `Database__MigrateOnStartup`, `ConnectionStrings__Default`. `DepartmentId`/`SbuId` **bắt buộc đặt tường minh** (nếu rỗng, tích hợp báo `NotConfigured` thay vì kéo dữ liệu ngoài phạm vi D-001).
