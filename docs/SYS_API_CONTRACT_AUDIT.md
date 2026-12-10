# SYS API CONTRACT AUDIT

Nguồn: `ETEK_SYS_API_Integration_Spec_v1.0.0` (02, 03, 04). Nhãn bằng chứng giữ theo bộ spec. **Chưa có cuộc gọi live nào** trong toàn bộ công việc này.

| Endpoint | Method | Request contract | Triển khai | Kiểm thử | Live SYS | Ghi chú |
|---|---|---|---|---|---|---|
| `/token` | POST form | Có (VERIFIED_FROM_WORKFLOW) | `SysTokenProvider` | HTTP mock (form fields, cache, hết hạn, lỗi, không lộ secret) | **Chưa** | Response shape chưa từng xuất ra → giả định OAuth2 chuẩn `access_token`/`expires_in`; thiếu `access_token` ⇒ lỗi ContractMismatch hiển thị rõ. PROVISIONAL |
| `/api/Project/SearchProject` | POST | Có, 33 trường | `SearchProjectsAsync` | Mock: so khớp tập khóa **chính xác**, phân trang động | **Chưa** | `SBUId` giữ `null` như captured; `DepartmentId` từ cấu hình |
| `/api/Solution/SearchSolution` | POST | Có, 36 trường | `SearchSolutionsAsync` | Mock như trên | **Chưa** | Giữ `totalenoughData` v.v. như captured |
| `/api/customer-requirement/search` | POST | Có (cùng cấu trúc) | `SearchCustomerRequirementsAsync` | Mock | **Chưa** | Quy tắc nhắc việc của n8n **không** phải quy tắc ứng dụng |
| `/api/ScheduleDA/GetListPlanByProjectId` | POST | Có, 39 trường | `GetPlanItemsByProjectAsync` | Mock: `ProjectId` động, `Date` lấy từ đồng hồ, không có `undefined…` | **Chưa** | `DateStart`/`DateEnd` gửi `null` – **PROVISIONAL** (giá trị đúng chưa xác nhận); phản hồi chữ thường `listResult` được chấp nhận |
| `/api/Plans/SearchPlans` | POST | **Không** | **Không** | – | – | PARTIAL/chưa triển khai |
| `/api/Plans/SearchWorkingTime` | POST | **Không** | **Không** | – | – | PARTIAL |
| `/api/WorkDiary/SearchWorkDiary` | POST | **Không** | **Không** | – | – | PARTIAL |
| `/api/WorkDiary/SearchWorkingTime` | POST | **Không** | **Không** | – | – | PARTIAL |
| `ComboboxCommon/*` (employee, group, SBU, department, work type) | GET/POST | **Không** | **Không** | – | – | Không suy diễn headcount/trạng thái làm việc |
| `/api/Employees/CoefficientEmployee` | POST | **Không** | **Không** | – | – | Ý nghĩa chưa duyệt; không dùng làm điểm hiệu suất |

## Ràng buộc chỉ-đọc (có test)
- `SysReadClient.AllowedPaths` chỉ gồm 4 đường dẫn search/read; mọi đường dẫn khác bị từ chối trước khi gọi mạng (`InvalidOperationException`).
- Mọi request là `POST` tới đường dẫn trong allow-list (test ghi lại toàn bộ request); không có từ khóa create/update/delete/… trong allow-list (test).
- `ISysReadClient` chỉ có phương thức `Search*/Get*`, không có `Send/Post/Put/Delete` chung (test reflection).
- Tất cả request tới SYS là POST **vì SYS dùng POST cho search**; đây là đọc, không phải ghi.

## Điểm chưa xác nhận (cần phản hồi/capture sạch)
1. Hình dạng response `/token` (tên trường, `expires_in`, loại token).
2. Cách SYS phân trang: tổng số bản ghi nằm ở trường nào; `PageNumber` có được tôn trọng không. Hiện dùng: dừng khi trang rỗng / ngắn hơn `PageSize` / không có ID mới / chạm `MaxPages` (khi đó trạng thái **Partial**, hiển thị rõ).
3. `GetListPlanByProjectId` có phân trang không; field ID/ngày/trạng thái hoàn thành của từng mục.
4. Giá trị hợp lệ của `DateStart`/`DateEnd`.
5. Có rate limit không (D-011).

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
