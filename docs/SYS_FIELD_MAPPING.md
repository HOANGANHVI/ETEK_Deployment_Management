# SYS FIELD MAPPING (backend DTO ↔ SYS)

> **CẬP NHẬT 2026-12-02 – đã đối chiếu với response SYS THẬT.** Mục "Project/Solution" dưới đây (dựa trên workflow n8n) đã **bị thay thế** bởi bảng "Ánh xạ đã xác minh trên dữ liệu thật" ở cuối file. Các trường ngày của workflow (`PlanFinishDate`, `StartDate`, `FinishDate`, `ActualDueDate` cho dự án) không tồn tại trong response dự án thật.


Nguyên tắc: trường **quan sát được** được ánh xạ nguyên văn; **không diễn giải** mã trạng thái/ngày. Giá trị `…Raw` là chuỗi thô SYS trả về. Nguồn: workflow n8n + HAR cũ (OBSERVED, chưa kiểm chứng live).

## Project → `ProjectItem` (`/api/sys/projects`)
| DTO | SYS field | Trạng thái |
|---|---|---|
| `id` | `Id` | khóa ổn định (OBSERVED) |
| `code`, `name`, `customerName`, `departmentName` | `Code`, `Name`, `CustomerName`, `DepartmentName` | OBSERVED |
| `receiverName` | `RecieverName` (sic) | OBSERVED; **không** join theo tên; `ReceiverId` còn trong payload thô |
| `startDate`, `finishDate`, `planFinishDate`, `actualDueDate` | `StartDate`, `FinishDate`, `PlanFinishDate`, `ActualDueDate` | chuỗi thô; ngữ nghĩa + múi giờ **TBD** |
| `statusRaw`, `statusLateRaw` | `Status`, `StatusLate` | **thô**; map 0–5 trong workflow chỉ là chú thích workflow, không phải enum chính thức |
| `updateDate` | `UpdateDate` | thô |

## Solution → `SolutionItem`
`Id, Code, Name, ProjectId (liên kết bằng ID), ProjectCode, ProjectName, CustomerName, RecieverName, Status, StatusLate, PlanStartDate, PlanDueDate, ActualStartDate, ActualDueDate, PlanFinishDate` – cùng quy tắc: thô, không diễn giải. Chú thích "1 Đang triển khai; 3 Trễ hoàn thành; 4 Đã chốt GP; 5 Đã chốt Báo giá; 6 Hủy; 7 Tạm dừng" **không** được áp dụng.

## Customer requirement → `RequirementItem`
`Id, Code, Name, CustomerName, RecieverName, Status, NgayKHCanBG`. Quy tắc nhắc việc của n8n (loại `IsChosen`, Status 2; trễ/≤3 ngày) **không** được áp dụng.

## Project plan → `ProjectPlanDto` (`/api/sys/projects/{id}/plan`)
Một bản ghi/dự án (khóa = SYS ProjectId), `items[]` = `PlanName, StageName, ContractName, PhaseName, ResponsiblePersionName (sic), InternalStatus` + payload thô. `InternalStatus` **chỉ hiển thị**; `!= "OK"` không bao giờ được dùng để kết luận quá hạn (test UI xác nhận không có kết luận quá hạn).

## Chưa ánh xạ (thiếu contract)
Employee/organization, Plans (task có `PlanDueDate`, `DoneRatio`, `IsOverdue`), Planned working time, Work diary (`TotalTime` không mặc định là actual đã xác thực), Employee coefficient (không dùng làm điểm hiệu suất), trạng thái làm việc nhân sự (không suy từ combo).

## Quy tắc tính toán (backend)
`DueStateCalculator.Evaluate(plannedDue?, isCompleted, nowUtc)`: Completed ⇒ không bao giờ Overdue; thiếu ngày hạn ⇒ `Unknown`; còn lại so ngày theo UTC+7. **Chưa gắn vào trường SYS nào** cho đến khi xác nhận (a) trường nào là "hạn kế hoạch", (b) dấu hiệu hoàn thành của từng thực thể. Không dùng `InternalStatus`/`StatusLate` thay cho phép tính này khi chưa xác nhận.

## Hiển thị ngày ở UI
`sysDate()` hiển thị đúng phần ngày của chuỗi SYS (không đổi múi giờ). Thời điểm do ETEK sinh (đồng bộ) hiển thị theo `Asia/Ho_Chi_Minh`.

## Ánh xạ đã xác minh trên dữ liệu thật (34 dự án / 297 giải pháp / 721 yêu cầu / 1.335 mục kế hoạch)
Tỷ lệ = số bản ghi có giá trị. Mọi mã trạng thái/ngày giữ nguyên dạng chuỗi thô.

**Project → `ProjectItem`:** `Id`(34), `Code`(34), `Name`(34), `CustomerName`(34), `DepartmentName`(34), `DateFrom`(32), `DateTo`(32), `KickOffDate`(34), `CreateDate`(34), `Status`(34, chuỗi), `StatusReality`(34), `Priority`(34, số), `ManageId`(34), `TenNguoiPhutrach`(34), `NguoiPhuTrachQLDA`(34), `EmployeeGroupId`(16). **Rỗng 100%:** `ActualStartDate`, `ActualEndDate`, `Progress`, `StatusProject`, `UpdateDate` (không dùng).

**Solution → `SolutionItem`:** `Id`(297), `Code`, `Name`, `CustomerName`, `ReceiverId`(287), `RecieverName`(287), `Status`(số 1,3,4,5,6), `StatusLate`(boolean, toàn bộ false), `PlanStartDate`(295), `PlanDueDate`(295), `PlanFinishDate`(291), `ActualStartDate`(18), `ActualDueDate`(251; có giờ — có vẻ là thời điểm ghi nhận, ngữ nghĩa TBD), `CustomerRequirementId`/`CustomerRequirementCode`(297). **`ProjectId`/`ProjectCode` rỗng 297/297**; liên kết dự án chỉ qua `ListProjectSolution[]` (23/297) gồm `ProjectId`, `ProjectCode`, `ProjectName`, `SolutionId`.

**Customer requirement → `RequirementItem`:** `Id`(721), `Code`, `Name`, `CustomerName`, `Reciever`(ID, 430), `RecieverName`(430), `Status`(số 1,2,4), `NgayKHCanBG`(721), `PlanFinishDate`(562), `ReceiptDate`(721), `ListSolution[]`(354). `StatusYCKH` rỗng.

**Project plan → `PlanItemDto`** (1 bản ghi/dự án; mảng mục): `Id`, `ParentId`(1.268; phân cấp), `Level`(0/1), `PlanName`(885), `StageName`(157), `ContractName`(221), `PhaseName`(72), `ResponsiblePersionName`(859), `MainUserId`(859), `DoneRatio`(số 0–100), `Status`(1–4), `InternalStatus`(1.327; chuỗi do SYS tính, ví dụ "OK", "QUÁ HẠN HOÀN THÀNH" — **không dùng làm quy tắc quá hạn**), `PlanStartDate`/`PlanDueDate`(1.258), `ContractStartDate`(342)/`ContractDueDate`(315), `EstimateTime`(1.310, đơn vị chưa xác nhận). Không có `ProjectId` trong từng mục.

**Phân trang đã xác minh:** `PageNumber` được tôn trọng; `TotalItem` trong envelope chính xác; trang sau trang cuối rỗng; `PageSize` 1000 được chấp nhận; plan không phân trang.

**Không gian ID (ĐÃ ĐÍNH CHÍNH 2026-12-02, đối chiếu với danh sách nhân viên phòng):**
- **ID nhân viên (EmployeeId):** `ManageId` (dự án), `ReceiverId` (giải pháp), `Reciever` (yêu cầu KH) và `EmployeeId` của `POST Employees/CoefficientEmployee` — khớp nhau (ManageId 10/12, ReceiverId 26/32, Reciever 24/77 nằm trong danh sách phòng 48 người; phần còn lại là người ngoài phòng).
- **ID tài khoản người dùng (UserId):** `MainUserId` / `ListIdUserId` của mục kế hoạch (60 ID) và `EmployeeId` của yêu cầu KH (70 ID) — **0 ID khớp** với bất kỳ ID nhân viên nào. Đây là không gian ID khác (tài khoản), chưa có ánh xạ UserId ↔ EmployeeId nên **không gộp**.
- (Nhận định trước đó cho rằng `MainUserId` cùng không gian ID với nhân viên là **sai** và đã được sửa trong code, API và giao diện.)

**Danh sách nhân viên phòng — `POST /api/Employees/CoefficientEmployee`** (đọc từ mã JavaScript công khai của trang SYS "Hệ số năng lực nhân viên"; trang gọi lần này khi mở, và có thêm `UpdateCoefficientEmployee` là **GHI – không bao giờ gọi**):
- Request: `{ Date:"", SBUId, DepartmentId, Code:"", Year, ProjectId:"", ModuleGroupId:"" }`. Response: `{ ListData: [...] }` (không có tổng/phân trang) — 48 dòng, 48 `EmployeeId` khác nhau.
- Trường: `EmployeeId`, `EmployeeName`, `EmployeeCode`, `Month`, `Coefficient`, `ListCoefficient`[12], `Id`/`Year` (null).
- ETEK chỉ lưu `EmployeeId`, `EmployeeName`, `EmployeeCode`. **Hệ số năng lực không được lưu hay hiển thị** (ý nghĩa chưa được phê duyệt, không dùng làm điểm hiệu suất).
- Danh sách này **không chứng minh** đang làm/đã nghỉ.
