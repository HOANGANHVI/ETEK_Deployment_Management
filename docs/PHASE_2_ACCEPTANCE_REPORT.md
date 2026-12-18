# PHASE 2 – ACCEPTANCE REPORT

Ngày: 2026-12-02. Phân loại: **PASS** (đã thực hiện, có bằng chứng) · **PARTIAL** · **BLOCKED** · **NOT TESTED**.
Không commit/push; không ghi vào SYS; không có credentials trong repo (đã quét: 0 lần xuất hiện mật khẩu; chỉ username `tuan.nd` trong tài liệu).

## Kết luận
Chuỗi **SYS thật → PostgreSQL → API ETEK → giao diện chế độ SYS** đã chạy thật (cập nhật sau khi Product Owner cấp quyền PostgreSQL local). Đã đồng bộ đầy đủ, chạy lại lần 2 không tạo trùng, mô phỏng SYS lỗi vẫn giữ dữ liệu, Worker chạy theo lịch, API (code của repo) đọc từ PostgreSQL và giao diện hiển thị dữ liệu thật. Mọi thao tác với SYS đều là đọc. Phần **chưa** nghiệm thu: SSO/OIDC thật, phân quyền Team Lead (thiếu nguồn mapping), các endpoint thiếu contract, và vài mục kiểm thử live nhỏ ghi ở bảng.

## Bảng nghiệm thu (15 mục bắt buộc)
| # | Hạng mục | Trạng thái | Bằng chứng |
|---|---|---|---|
| 1 | SYS environment | **PASS** | Host `api.sys.etek.com.vn`; tài khoản `tuan.nd` đăng nhập được |
| 2 | Authentication thực tế | **PASS** | `POST /token` form-urlencoded, HTTP 200, **không cần `client_secret`** (client đã đổi thành tùy chọn). Response: `access_token`, `token_type`, `expires_in`=604799 (~7 ngày), `.issued`, `.expires` + thông tin tài khoản. Token sai ⇒ **HTTP 401** (body không phải JSON object). Cách "refresh": cấp lại bằng `/token` (client làm mới đúng 1 lần khi gặp 401, có test mock) |
| 3 | DepartmentId/SbuId | **PASS** | `departmentId` và `sbuId` trong token **khớp** hai ID trong spec; phòng = PHÒNG TRIỂN KHAI DỰ ÁN CÔNG NGHIỆP VÀ DÂN SINH, SBU = KHỐI THIẾT KẾ & SẢN XUẤT. Không hard-code trong business logic (cấu hình bắt buộc) |
| 4 | Endpoint gọi live | **PASS** | `/token`, SearchProject, SearchSolution, customer-requirement/search, GetListPlanByProjectId — tất cả HTTP 200, chỉ POST tới endpoint search/đọc |
| 5 | Số bản ghi SYS đọc | **PASS** | 34 dự án · 297 giải pháp · 721 yêu cầu KH · 34 kế hoạch (1.335 mục) — khớp `TotalItem` của SYS |
| 6 | Số bản ghi đồng bộ vào PostgreSQL | **PASS** | `etek_dev` (PostgreSQL local): `sys_record` = 721 customer_requirement + 34 project + 34 project_plan + 297 solution = **1.086**; `sys_record_revision` = 1.086; 0 nhóm trùng `(dataset, sys_id)` |
| 7 | Dataset có dữ liệu thật | **PASS** | project, solution, customer_requirement, project_plan (đều có trong PostgreSQL) |
| 8 | PostgreSQL version & migration | **PASS** | PostgreSQL **16.15** (Windows). Tạo DB trống mới `etek_dev` (các DB khác trên máy không bị động tới). Áp `InitialSysMirror` + `AddAuditLog`; bảng trong schema `app`: `audit_log`, `sync_run`, `sys_record`, `sys_record_revision`. Không có thao tác phá hủy |
| 9 | Idempotency | **PASS (live, PostgreSQL)** | Lần 2: `ins=0 upd=0`, unchanged = 34/297/721/34, số bản ghi và revision giữ nguyên (1.086), 0 trùng. Kiểm tra đột biến ở test cũng bắt được lỗi |
| 10 | Recovery khi SYS lỗi | **PASS (live, PostgreSQL)** | Đồng bộ với SYS không truy cập được (địa chỉ không tồn tại, không tạo lỗi đăng nhập trên SYS thật): 4/4 dataset `Failed/Transient` được ghi vào `sync_run`; dữ liệu tốt (1.086 bản ghi) **không đổi**. Cô lập dataset lỗi: PASS ở test (chưa mô phỏng live) |
| 11 | Worker | **PASS (live, chạy 110 giây)** | Chạy `ETEK.DeploymentManagement.Worker` thật với chu kỳ 1 phút / tick 10 giây: 2 chu kỳ cách nhau ~1 phút, mỗi chu kỳ 4 dataset `Succeeded`, không chồng lấn, không crash. Mặc định chính thức vẫn 30 phút (D-011). Chống chồng lấn nhiều instance: PASS ở test, chưa chạy 2 Worker thật |
| 12 | Authentication/Authorization | **PARTIAL / BLOCKED** | Backend: phân quyền phía server, scope suy ra từ claims đã xác thực, không nhận ID từ request; Department Head đọc được, Team Lead/Employee 403 (D-008 chưa có nguồn mapping), chưa đăng nhập ⇒ 401; anonymous chỉ Development/Testing, **Production từ chối khởi động nếu bật**; audit log sync thủ công (PASS ở test; chưa kiểm trên PostgreSQL live). **BLOCKED:** SSO/OIDC thật và mapping Team Lead↔nhóm. API chưa mở cho người dùng thật |
| 13 | Endpoint còn thiếu | **PARTIAL** | Plans/SearchPlans, WorkingTime, WorkDiary, Employee/Organization: **không có HAR/contract trong repo** (chỉ tên endpoint trong spec 08/10/11). Không tự tạo request body |
| 14 | Vấn đề bảo mật còn tồn tại | xem dưới | |
| 15 | Quyết định cần PO | xem dưới | |

## Phát hiện từ dữ liệu thật (mock test không thể phát hiện) — đã sửa
1. **Giải pháp:** `ProjectId`/`ProjectCode` **trống ở 297/297**; liên kết dự án nằm trong mảng `ListProjectSolution` (chỉ **23/297** giải pháp có). → DTO/lọc theo dự án dùng `ListProjectSolution`; giải pháp không có liên kết hiển thị "—", không đoán theo tên.
2. **Dự án:** `PlanFinishDate`/`StartDate`/`FinishDate`/`ActualDueDate` (từ workflow n8n) **không tồn tại** trong response thật (0/34). Trường thật: `DateFrom`, `DateTo` (32/34), `KickOffDate` (34/34), `Status`, `StatusReality`, `Priority` (số), `TenNguoiPhutrach`, `NguoiPhuTrachQLDA`, `ManageId`; `ActualStartDate`/`ActualEndDate`/`Progress`/`UpdateDate`/`StatusProject` **rỗng 100%**. → ánh xạ và UI đã sửa.
3. **Kế hoạch (plan item):** có `Id`, `ParentId` (phân cấp), `DoneRatio`, `Status`, `InternalStatus`, `PlanStartDate`/`PlanDueDate` (1.258/1.335), `ContractStartDate/DueDate`, `EstimateTime`, `MainUserId`, `ResponsiblePersionName`; **không có** `ProjectId` trong từng mục (dùng ProjectId của dự án cha). `InternalStatus` có các giá trị như "OK", "QUÁ HẠN HOÀN THÀNH"… là cờ do SYS tự tính — **vẫn không dùng** làm quy tắc quá hạn.
4. **Phân trang đã xác minh:** `PageNumber` được tôn trọng; envelope có `TotalItem` chính xác (34/297/721); trang sau trang cuối là **trang rỗng**; `PageSize` 1000 vẫn được chấp nhận; `GetListPlanByProjectId` **không phân trang** (1 phản hồi/dự án, envelope `listResult` chữ thường). Sync nay đối chiếu với `TotalItem` và báo `Partial/IncompleteVsTotal` nếu thiếu.
5. Các giá trị trạng thái thực tế: Project `Status` ∈ {1,2,5,8,9}, `StatusReality` ∈ {1,2,5,6,8,9}; Solution `Status` ∈ {1,3,4,5,6}; Requirement `Status` ∈ {1,2,4}; plan `Status` ∈ {1,2,3,4}. **Ý nghĩa chưa được xác nhận** nên giữ nguyên dạng thô.
6. Có thể suy ra ID nhân sự ổn định từ dữ liệu (`ManageId`, `ReceiverId`, `MainUserId` cùng một không gian ID) — **chưa dùng** để dựng danh sách nhân sự (không phải roster/headcount chính thức); là cơ hội cho D-008 khi PO cho phép.

## Chạy kiểm tra (2026-12-02)
| Hạng mục | Kết quả |
|---|---|
| Backend build | **PASS** 0 lỗi; 2 cảnh báo NU1903 (gói SQLite, chỉ dự án test) |
| Backend tests | **PASS** 113/113 (Domain 5, Integration 108: client HTTP-mock, sync SQLite, API, authorization, audit, scheduler) |
| Frontend typecheck / build | **PASS** (bundle ≈ 880 kB, **chưa** code-split) |
| Frontend tests | **PASS** 52/52 (27 demo + 25 chế độ SYS) |
| Quét tĩnh: lời gọi ghi tới SYS | **PASS** — 0 PUT/DELETE/PATCH; POST duy nhất = client allow-list + `/token`; allow-list 4 đường dẫn (test) |
| Quét tĩnh: credentials trong repo | **PASS** — 0 mật khẩu/token |
| Chế độ demo | **PASS** — test render 13 route, không gọi backend |
| Chế độ SYS (UI + dữ liệu thật) | **PASS** — API của repo chạy trên PostgreSQL (`etek_dev`), giao diện qua proxy Vite; Edge headless: Tổng quan (4 dataset Succeeded, 1.086 bản ghi, "Đã cấu hình"), Dự án (34), chi tiết dự án (thông tin + kế hoạch 8 mục với PlanStart/PlanDue/DoneRatio), `/api/source`, projects/solutions/requirements/plan trả đúng 34/297/721/8. **NOT TESTED:** click chuột thật |
| Worker chạy thật | **PASS** (xem mục 11) |
| PostgreSQL | **PASS** (xem mục 6, 8, 9, 10) |

## Vấn đề bảo mật còn tồn tại
- Chưa có SSO/OIDC thật; API **không được mở cho người dùng thật** (D-014/D-015). Admin key là cơ chế tạm.
- Mật khẩu `tuan.nd` đã xuất hiện trong lịch sử chat: nên đổi sau đợt kiểm thử. Token SYS có hạn ~7 ngày (không lưu ở đâu).
- File SQLite tạm (host chạy thử trước đó) và PostgreSQL `etek_dev` chứa dữ liệu SYS thật (tên khách hàng, người phụ trách): SQLite ở thư mục scratchpad của phiên (ngoài repo, cần xóa); `etek_dev` do tôi tạo, các DB khác không bị động tới.
- Tài khoản `postgres` (superuser) đã được dùng để tạo DB: nên tạo user riêng quyền hạn thấp cho ETEK và đổi mật khẩu `postgres` vì đã xuất hiện trong chat.
- Khóa chống chạy trùng dựa trên bảng `sync_run` (không phải khóa phân tán thật sự).
- `ConfigureHttpClient` dùng timeout cố định; chưa có rate-limit/chiến lược chống tải riêng cho SYS (D-011: chưa biết giới hạn của SYS).

## Quyết định / việc cần Product Owner
1. (Đã xong) Quyền PostgreSQL — khuyến nghị tạo user riêng cho ETEK thay vì dùng `postgres`.
2. Cung cấp request body (HAR/capture sạch) cho Plans, WorkingTime, WorkDiary, Employee/Organization.
3. Xác nhận ý nghĩa mã trạng thái (Project `Status`/`StatusReality`, Solution `Status`, Requirement `Status`, plan `Status`) và trường "hạn chính thức"/"hoàn thành" để gắn `DueStateCalculator`.
4. Cho phép (hoặc không) suy ID nhân sự từ `ManageId/ReceiverId/MainUserId` làm nguồn tạm cho mapping D-008.
5. SSO provider (OIDC authority/audience, claim vai trò & EmployeeId).
6. Có muốn tiếp tục các hạng mục giao diện đã hoãn: export CSV, code-splitting, responsive <760 px (theo phản hồi "giao diện OK" nên chưa làm).

## Bổ sung – Trang Tổng quan có biểu đồ (dữ liệu thật)
- Backend: `GET /api/sys/summary` (số liệu tổng hợp tính từ bản đã đồng bộ; mỗi biểu đồ cộng lại đúng bằng số bản ghi, giá trị thiếu hiển thị "(trống)") và bộ lọc `?status=` (khớp chính xác giá trị thô) cho danh sách dự án/giải pháp/yêu cầu.
- Giao diện chế độ SYS: 4 KPI; donut dự án theo `Status`; cột theo `StatusReality`, `Priority`, tháng `DateTo`; **lịch dự án (DateFrom→DateTo) dạng Gantt** kèm đường "hôm nay" (giờ VN); mục kế hoạch theo nhóm `DoneRatio` và `Status`; giải pháp theo `Status` / tháng `PlanDueDate`; yêu cầu theo `Status` / tháng `NgayKHCanBG`. Bấm vào cột/lát của Status để mở danh sách đã lọc.
- Cố ý **không** có: biểu đồ "đúng hạn/trễ hạn", xếp hạng người phụ trách/nhân sự theo số lượng, nhãn nghĩa cho mã trạng thái (chưa được xác nhận).
- Kiểm tra: backend 124/124, frontend 56/56, build OK; Edge headless xác nhận biểu đồ hiển thị trên dữ liệu PostgreSQL thật (34 dự án, 297 giải pháp, 721 yêu cầu, 1.335 mục kế hoạch). Chưa kiểm click chuột thật.

## Bổ sung – Tình trạng trễ / đã xong / chưa xong (quy tắc TẠM THỜI)
- Yêu cầu của Product Owner: thấy việc nào trễ, đã xong, chưa xong. Mã `Status` chưa giải mã được nên tình trạng được **suy ra từ ngày và tiến độ** (chi tiết, bằng chứng và câu hỏi cần duyệt: `STATUS_RULES_PROVISIONAL.md`).
- Backend: `ProvisionalStatusRules` (dùng `DueStateCalculator`, giờ VN; không dùng `InternalStatus`); API `/api/sys/plan-items` (mục kế hoạch xuyên dự án, lọc `state`), bộ lọc `state` cho dự án/giải pháp, số liệu `…ByState` trong `/api/sys/summary`.
- Giao diện: cột "Tình trạng (suy ra)" + thẻ lọc trên Dự án / Giải pháp; trang **Theo dõi công việc** và **Công việc quá hạn** (hết PARTIAL) với số ngày trễ; 3 biểu đồ tròn tình trạng; lịch dự án tô màu theo tình trạng; hộp giải thích quy tắc luôn hiển thị.
- Kết quả trên dữ liệu thật: mục kế hoạch Hoàn thành 671 / Quá hạn 286 / Còn hạn 201 / Không tính 102 / Chưa có hạn 74 / Hôm nay 1; giải pháp Hoàn thành 95 / Quá hạn 13 / Còn hạn 2 / Không tính 187; dự án Có việc quá hạn 18 / Đang thực hiện 10 / Chưa có kế hoạch 4 / Hoàn thành 1 / Chưa bắt đầu 1. Đối chiếu độc lập bằng SQL khớp (ví dụ giải pháp quá hạn 13 = 2+7+3+1 theo Status).
- Kiểm tra: backend 152/152, frontend 60/60, build OK. **Trạng thái: PARTIAL** — quy tắc là tạm thời, chờ xác nhận; chưa kiểm click chuột thật.

## Bổ sung – Màn Nhân sự (suy ra từ dữ liệu SYS, KHÔNG phải roster)
- Lý do: chưa có contract endpoint nhân sự (HAR) nên chưa có danh sách chính thức. Product Owner đồng ý làm trước một danh sách tạm.
- Nguồn nhận diện (theo SYS employee ID ổn định, không ghép theo tên): `project.ManageId`, `solution.ReceiverId`, `requirement.Reciever`, `plan.MainUserId`, `plan.ListIdUserId` (mảng GUID, luôn chứa MainUserId — xác minh 859/859). Tên lấy theo cách viết phổ biến nhất; tên ghép bằng dấu phẩy ở mục nhiều người **không** gán cho một người; tên chưa biết hiển thị "(chưa có tên)".
- API: `GET /api/sys/employees`, `GET /api/sys/employees/{id}`, `GET /api/sys/plan-items?employeeId=`. Giao diện: danh sách + trang chi tiết (dự án quản lý, giải pháp/yêu cầu nhận, mục kế hoạch liên quan với tình trạng suy ra) + chip lọc ở trang Theo dõi công việc.
- Kết quả trên dữ liệu thật: **142 người** (134 có tên, 8 chưa có tên); 60 người có mục kế hoạch; 12 người quản lý dự án. Nhiều người đồng phụ trách: 84/1.335 mục; 450 mục chưa gán người.
- Giới hạn có chủ đích: không có trạng thái làm việc, phòng/nhóm, chức vụ (hiển thị "Chưa xác định"); người không xuất hiện trong dữ liệu sẽ vắng mặt; danh sách **chỉ sắp theo tên** (backend bỏ qua mọi yêu cầu sắp theo khối lượng/quá hạn); các con số là số bản ghi liên quan, không dùng đánh giá hay xếp hạng; chỉ Department Head đọc được (Team Lead/Employee vẫn 403 — D-008).
- Kiểm tra: backend 162/162, frontend 64/64, build OK. **Trạng thái: PARTIAL** (danh sách suy ra, chưa phải nguồn chính thức; chưa kiểm click chuột thật).
- Để thay bằng danh sách chính thức: cần HAR của endpoint nhân viên (theo phòng/nhóm/trạng thái) hoặc file CSV (EmployeeId, họ tên, nhóm, trưởng nhóm, trạng thái).

## Bổ sung – Nhân viên phòng từ trang SYS "Hệ số năng lực nhân viên" + ĐÍNH CHÍNH
- **Nguồn:** theo chỉ dẫn của Product Owner, đọc mã JavaScript công khai của trang `https://softs.etek.com.vn/#/nhan-vien/he-so-nang-luc-nhan-vien` để lấy request thật. Trang gọi `POST Employees/CoefficientEmployee` (đọc, khi mở trang) và có nút gọi `Employees/UpdateCoefficientEmployee` (**ghi** — bị chặn: không nằm trong allow-list, có test).
- **Live:** 1 lần gọi đọc, HTTP 200, 48 nhân viên (48 EmployeeId khác nhau). Đồng bộ dataset `employee` vào PostgreSQL: 48 bản ghi; **0 payload chứa dữ liệu hệ số** (chỉ lưu EmployeeId/Name/Code).
- **Màn Nhân sự:** tab "Nhân viên phòng" (48, kèm Mã NV), "Khác (xuất hiện trong dữ liệu)" (54), "Tất cả" (102). 28/48 người trong phòng có liên kết với dự án/giải pháp/yêu cầu; 20 người không có liên kết nào (vẫn được liệt kê). 9 người có giải pháp quá hạn (theo quy tắc tạm thời).
- **ĐÍNH CHÍNH:** mục "Màn Nhân sự" trước đó gộp `MainUserId`/`ListIdUserId` của mục kế hoạch vào nhân viên với giả định cùng không gian ID. Đối chiếu với danh sách phòng cho thấy **0/60 ID khớp** → đó là ID **tài khoản người dùng**, không phải nhân viên. Đã sửa: mục kế hoạch được tách thành màn **Tài khoản phụ trách mục KH** (60 tài khoản; `GET /api/sys/plan-assignees`; `plan-items?assigneeId=`), không quy cho nhân viên. Số "142 người" ở phần trước **không còn đúng**.
- **Giới hạn:** chưa có ánh xạ tài khoản ↔ nhân viên nên **chưa thể** hiển thị "mục kế hoạch của từng nhân viên"; chưa có trạng thái làm việc/nhóm/trưởng nhóm; danh sách phòng chưa chứng minh "đang làm".
- **Cần từ Product Owner:** cách ánh xạ UserId ↔ EmployeeId (ví dụ trang/endpoint tài khoản người dùng, hoặc file CSV), và xác nhận nghĩa của danh sách "Hệ số năng lực" (có bao gồm nhân viên đã nghỉ không?).
- Kiểm tra: backend 179/179, frontend 67/67, build OK.

## Bổ sung – Trang chi tiết giải pháp / yêu cầu khách hàng
- Từ màn nhân sự (và danh sách giải pháp, yêu cầu, chi tiết dự án) bấm vào mã giải pháp hoặc yêu cầu sẽ mở trang chi tiết: `/solutions/:id`, `/requirements/:id`.
- API mới (chỉ đọc, cùng bộ lọc quyền Department Head): `GET /api/sys/solutions/{id}`, `GET /api/sys/customer-requirements/{id}`. Yêu cầu trả kèm danh sách giải pháp nối bằng `CustomerRequirementId` (không nối theo mã/tên).
- Live: yêu cầu YC.5534 có 1 giải pháp, khớp số SYS ghi. Giải pháp hiển thị ngày, Status thô, tình trạng suy ra, dự án liên kết.
- Kiểm tra: backend 178 integration (+4) và 5 domain, frontend 71/71, `tsc -b` sạch.

## Bổ sung – Mọi trang mở đầu bằng thống kê và biểu đồ
- Mỗi màn hình (Dự án, Giải pháp, Yêu cầu KH, Nhân sự, Tài khoản phụ trách mục KH, Theo dõi công việc, Công việc quá hạn, Đồng bộ & Quản trị, chi tiết dự án/giải pháp/yêu cầu/nhân sự, và các trang PARTIAL) có khối KPI + biểu đồ ở đầu trang (`SysStats.tsx`).
- Backend bổ sung số liệu tổng hợp chỉ đọc: `GET /api/sys/employees/summary`, `GET /api/sys/plan-assignees/summary`; `GET /api/sys/summary` thêm `requirementsBySolutionCount`, `solutionsByProjectLink`, `planOverdueByProject`. Các phân bố là của nhóm (khoảng giá trị), không xếp hạng cá nhân.
- Trang PARTIAL (Workload, Báo cáo, Thông báo) hiển thị số liệu đã đồng bộ liên quan; phần dữ liệu chưa có contract vẫn ghi rõ là chưa có.
- Live: nhân viên phòng 48 (28 có liên kết, 20 chưa, 9 có giải pháp quá hạn), 60 tài khoản được giao 971 lượt, 23/297 giải pháp đã gắn dự án.
- Kiểm tra: backend 181 integration + 5 domain, frontend 83/83, build sạch.

## Bổ sung – Kế hoạch dự án dạng cây (STT, mở rộng / thu gọn)
- Backend dựng cây từ `ParentId` (SYS `Level` bằng 0 ở mọi dòng nên không dùng): trả thêm `outline` (1, 1.1, 1.1.1…), `depth`, `childCount`; mục mồ côi thành gốc; vòng lặp không gây treo.
- Chi tiết dự án: cột STT, nút ▸/▾ trên mục cha (kèm số con), "Mở rộng tất cả" / "Thu gọn tất cả", "Hiển thị x/y mục". Trang Theo dõi công việc/Quá hạn có cột "STT (trong dự án)"; mọi danh sách phân trang có cột STT theo thứ tự trang.
- Sửa lỗi: tên mục trống khi SYS trả chuỗi rỗng (dùng `||` thay `??`).
- Kiểm tra: backend 182 integration + 5 domain, frontend 85/85.

## Bổ sung – Workload theo tài khoản, lịch sử trễ (D-016) và dự án tham gia
- **Workload** (`/workload`, `/workload/:id`; `GET /api/sys/workload[/{accountId}]`): theo tài khoản phụ trách mục kế hoạch; chỉ mục lá; khối lượng theo tuần (kế hoạch PlanStartDate–PlanDueDate), đến hạn theo tuần/tháng, tuổi nợ quá hạn, đỉnh số mục song song. Sắp theo tên, không xếp hạng. Ngưỡng tham chiếu cấu hình `Workload:PlannedConcurrentThreshold` (chưa đặt = không gắn nhãn).
- **Lịch sử** (bảng mới `plan_item_snapshot`, migration `AddPlanItemSnapshot` chỉ CreateTable, đã áp dụng vào etek_dev): ghi sau mỗi lần đồng bộ kế hoạch; đếm số lần chuyển sang quá hạn, đã trễ từ trước khi theo dõi, hoàn thành đúng hạn/muộn. Lần ghi đầu: 02/12/2026, 1.335 mục. Không suy diễn lịch sử trước đó.
- **Nhóm nhân viên:** dataset `employee_group` từ `POST ComboboxCommon/EmployeeGroup` (PO chỉ định): 47 nhóm (Id, Mã, Tên), KHÔNG có thành viên. 16/34 dự án có `EmployeeGroupId` nên hiện "Nhóm thực hiện".
- **Dự án tham gia của nhân sự:** quản lý (ManageId) + dự án của giải pháp người đó nhận. Liên kết giải pháp–dự án có `ProjectId` rỗng 100%, nên nối bằng mã dự án (ProjectCode, 13/23 khớp). 14/48 nhân viên phòng có dự án tham gia (10 người quản lý).
- **Đã thử và loại:** tham số `ProjectId` của `Employees/CoefficientEmployee` không lọc (48 người cho mọi dự án); `IdNhanVienKinhDoanh` chỉ khớp 1/34 (phòng kinh doanh khác).
- **Cần PO:** thành viên nhóm (`EmployeeGroup/GetEmployeeGroup` hoặc `PersonnelGroup/GetEmployeesByGroup` — đọc, chưa được cấp phép) và ánh xạ UserId↔EmployeeId.
- Kiểm tra: backend 192 integration + 5 domain; frontend 89/89.

## Bổ sung – Thành viên nhóm thực hiện (PO cấp phép PersonnelGroup/GetEmployeesByGroup)
- **Endpoint (đọc):** `POST PersonnelGroup/GetEmployeesByGroup/{groupId}` (không body; GroupId bắt buộc là GUID, kiểm tra trước khi gọi). Trả `Employees[]` (EmployeeId, EmployeeName, EmployeeCode, kinh nghiệm/kỹ năng). ETEK chỉ lưu EmployeeId/Tên/Mã + Capacity thô của nhóm; không lưu kinh nghiệm, kỹ năng, TotalCount. `EmployeeGroup/GetEmployeeGroup` trả HTTP 405 (không phải POST) nên không dùng và không đoán thêm.
- **Dataset `employee_group`:** 47 nhóm kèm thành viên (48 lần đọc: 1 danh sách + 47 nhóm). Mặc định đồng bộ 6 giờ/lần (`Sync__DatasetIntervalMinutes__employee_group`). Một nhóm đọc lỗi thì giữ nguyên bản ghi cũ của nhóm đó và lần chạy là Partial.
- **Dự án:** `GET /api/sys/projects/{id}/members` = quản lý (ManageId) + thành viên nhóm thực hiện, kèm vai trò, cờ "ngoài danh sách phòng". Trang dự án có thẻ "Thành viên tham gia".
- **Nhân sự:** thêm vai trò "Thành viên nhóm thực hiện" vào "Dự án tham gia" và dòng "Nhóm". Live: nhân viên phòng có dự án tham gia tăng từ 14 lên 36/48. Thành viên nhóm không thuộc danh sách phòng chỉ vào danh sách "Khác" khi nhóm của họ gắn với dự án đã đồng bộ.
- **Lưu ý:** "thành viên nhóm thực hiện" là suy ra từ `EmployeeGroupId` của dự án theo hướng dẫn của PO; 16/34 dự án có nhóm. `Capacity` của nhóm được lưu thô, chưa dùng vì chưa rõ ý nghĩa.
- Kiểm tra: backend 204 integration + 5 domain; frontend 92/92.

## Bổ sung – Người tham gia dự án (SYS ProjectEmployee, D-017)
- **Vấn đề:** nhân sự Nguyễn Đức Thành có tên trong dự án P389.2601 trên SYS nhưng không hiện ở trang nhân sự. Nguyên nhân: danh sách người tham gia của trang "Chỉnh sửa dự án" không nằm trong các dataset đã đồng bộ (chỉ có ManageId, EmployeeGroupId, ReceiverId); P389.2601 không gắn nhóm.
- **Endpoint (đọc):** `POST /api/ProjectEmployee/GetProjectEmployeeByProjectId?projectId={guid}` (GET trả 405), body `{}`, trả mảng. Trường dùng: EmployeeId, EmployeeName, Code, RoleId, RoleName, DepartmentName, StartTime, EndTime, Status. Không lưu: điện thoại, email, ảnh, Subsidy, Evaluate. Allow-list kiểm tra projectId là GUID trước khi gọi mạng; response không phải mảng là lỗi hợp đồng hiển thị rõ.
- **Dataset `project_employee`:** 1 bản ghi/dự án (SysId = project id), 1 lần đọc/dự án, mặc định 120 phút (`Sync__DatasetIntervalMinutes__project_employee`). Một dự án đọc lỗi thì giữ bản ghi cũ, lần chạy Partial; không có dự án nào thì DependencyMissing.
- **Hiển thị:** thẻ "Thành viên tham gia" của dự án có vai trò "Thành viên dự án (RoleName)" và khoảng ngày; trang nhân sự có dự án trong "Dự án tham gia" theo EmployeeId; người ngoài danh sách phòng nhưng tham gia dự án vào tab "Khác".
- **Kiểm tra:** backend 214 integration + 5 domain; frontend 93/93.
- **Lưu ý:** Status và RoleId chưa rõ nghĩa nên chỉ lưu; một nhân sự có 2 tên khác nhau trên cùng một ID (Nguyễn Đức Thành / Nguyễn Ngọc Dương) do các nguồn SYS khác nhau — chờ PO kiểm tra.

## Bổ sung – Lịch công việc của nhân sự (timeline) và sửa tên người quản lý dự án
- **API:** `GET /api/sys/employees/{id}` có thêm `timeline` (backend tính, giờ Asia/Ho_Chi_Minh): `entries[]` (kind project|solution|requirement, from/to yyyy-MM-dd, basis = trường SYS dùng, role), `activeToday`, `peakConcurrent` + `peakWeek` (tuần thứ Hai đầu tiên đạt mức cao nhất), `withoutDates` (mục thiếu ngày, không vẽ). Chỉ số mô tả, không chấm điểm.
- **Mốc ngày:** dự án = StartTime → EndTime của chính người đó trong ProjectEmployee; nếu không có thì DateFrom → DateTo của dự án. Giải pháp = PlanStartDate → PlanDueDate. Yêu cầu khách hàng = ReceiptDate → PlanFinishDate. Mục kế hoạch (công việc) CHƯA lên timeline vì được giao theo tài khoản SYS, chưa có ánh xạ tài khoản → nhân viên.
- **Giao diện:** trang nhân sự có 4 KPI (Đang diễn ra hôm nay, Nhiều nhất cùng lúc, Trên lịch, Chưa đủ ngày) và biểu đồ "Lịch công việc của nhân sự" (màu theo loại, đường đứt nét = hôm nay, bấm thanh để mở).
- **Sửa ghép tên ManageId (OBSERVED live 2026-12-03):** tên trong danh sách phòng của `ManageId` trùng `NguoiPhuTrachQLDA` ở 32/34 dự án và trùng `TenNguoiPhutrach` ở 0/34 (2 dự án ManageId ngoài danh sách phòng). Trước đây ETEK ghép `TenNguoiPhutrach` với `ManageId`, gây sai tên và tên phụ (ví dụ "Nguyễn Ngọc Dương" gắn cho Nguyễn Đức Thành). Nay `ManageId` mang tên `NguoiPhuTrachQLDA`; trang dự án hiển thị "QLDA (quản lý dự án)" kèm ManageId và "Người phụ trách (TenNguoiPhutrach)" riêng, không có ID. Ý nghĩa nghiệp vụ của TenNguoiPhutrach (có thể là KD phụ trách) chờ PO xác nhận.
- Kiểm tra: backend 216 integration + 5 domain; frontend 95/95; build OK. Kiểm tra live trên máy chủ dev SQLite (đồng bộ SYS chỉ đọc).

## Bổ sung – Sửa số người tham gia dự án (D-018)
- **Lỗi:** F044.2601 hiện 28 người tham gia, báo cáo của ban/SYS ghi 10 người (12 người sau khi SYS được cập nhật trong sáng 2026-12-03). Nguyên nhân: ETEK cộng toàn bộ thành viên nhóm thực hiện (NHÓM TK CƠ, suy ra từ EmployeeGroupId) vào người tham gia; một người (Lê Hải Sơn) thiếu do dữ liệu đồng bộ cũ hơn SYS.
- **Sửa:** người tham gia = danh sách ProjectEmployee của SYS + QLDA nếu SYS không liệt kê. `GET /api/sys/projects/{id}/members` có thêm `sysListed`; thẻ "Thành viên tham gia" ghi "N người theo danh sách nhân sự dự án (SYS)" và nhóm thực hiện chỉ là thông tin. "Dự án tham gia" của nhân sự không còn vai trò "Thành viên nhóm thực hiện".
- **Live sau khi đồng bộ lại:** F044.2601 = 12/12 người khớp SYS.

## Bổ sung – Màu nền dòng bảng bị đứt đoạn
- **Nguyên nhân gốc:** class dùng chung `.cell-wrap` (`display: inline-block`, dùng để giới hạn chiều rộng nội dung) bị gắn thẳng lên `<td>` ở bảng cây Kế hoạch dự án và bảng Lịch sử đồng bộ. Ô bị đổi khỏi `table-cell` nên nền của dòng cha (`tr.tree-parent td`), nền hover và viền dòng chỉ phủ phần nội dung, để lại mảng trắng.
- **Sửa tại nguồn:** `global.css` buộc mọi ô của `.table` và `.mini` giữ `display: table-cell`, nên mọi bảng dùng chung được bảo vệ. Hai chỗ dùng sai chuyển `.cell-wrap` vào `<span>` bên trong ô, thống nhất với các bảng khác. Không đổi màu, bố cục hay chức năng.
- **Rà soát:** mọi `<table className="table|mini">` (DataTable dùng chung, PagedList SYS, PlanTree, RunsTable, Dataset, Workload, mini table); không còn `<td>`/`<th>` mang class layout. Bảng có màu theo cấp chỉ có PlanTree (dòng cha). Đã kiểm tra bằng ảnh chụp: bảng cây (F044.2601, P389.2601), Theo dõi công việc, Đồng bộ & Quản trị.
- Kiểm tra: backend 216 integration + 5 domain; frontend 96/96; build OK.

## Bổ sung – Khai báo thông tin đăng nhập SYS bằng file .env cục bộ
- **Bối cảnh:** 2026-12-04, mọi lần đồng bộ thất bại `AuthFailed`; SYS trả `password_expired` ("Mật khẩu đã hết hạn") cho tài khoản đồng bộ. Trước đây mật khẩu chỉ truyền qua biến môi trường từng lần chạy nên dễ thiếu/lệch.
- **Cách làm (PO chọn):** API, Worker (và máy chủ dev) đọc file `.env` ở thư mục gốc repo khi khởi động (`DotEnv.ForConfiguration`). `.env` đã nằm trong `.gitignore`; không ghi mật khẩu vào code/appsettings (quy tắc 13). Biến môi trường thật luôn được ưu tiên hơn file; môi trường `Testing` không bao giờ đọc `.env` (test không dùng mật khẩu thật). Có thể chỉ file khác bằng `ETEK_ENV_FILE`. API kiểm tra D-015 sau khi nạp `.env`, nên file không thể bật đọc ẩn danh ở Production.
- **Đổi mật khẩu:** đổi trên SYS → sửa dòng `SysIntegration__Password=` trong `.env` → khởi động lại backend. Khi mật khẩu trống, backend báo `NotConfigured` và không gọi `/token` (không có nguy cơ khóa tài khoản).
- **Lỗi đăng nhập rõ ràng hơn:** khi `/token` bị từ chối, thông báo đồng bộ có mã lỗi OAuth của SYS (chỉ mã ngắn `[a-z_]`, ví dụ `password_expired`, `invalid_grant`) kèm hướng dẫn sửa `.env`; không bao giờ ghi `error_description` hay nội dung khác của phản hồi.
- Kiểm tra: backend 224 integration + 5 domain (thêm DotEnvTests, TokenErrorReasonTests).

## 2026-12-17 — Chặn đăng nhập lặp làm khóa tài khoản SYS
- Vấn đề: SYS khóa tài khoản sau 5 lần đăng nhập sai (Product Owner cung cấp). Trước đây mỗi dataset đến hạn lại gọi `/token` một lần, nên mật khẩu sai/hết hạn đủ khóa tài khoản trong một lượt đồng bộ.
- Sửa: sau lần đầu SYS từ chối đăng nhập (HTTP 4xx, trừ 408/429), tiến trình không gọi `/token` nữa; lỗi `AuthFailed` vẫn hiển thị ở trạng thái đồng bộ. Sửa `.env` rồi khởi động lại để thử lại.
- Giới hạn: trạng thái chặn nằm trong bộ nhớ. API và Worker mỗi tiến trình thử tối đa một lần, mỗi lần khởi động lại thêm một lần; không khởi động lại liên tục khi mật khẩu chưa đúng.
- Kiểm thử: 228 integration + 5 domain đạt; không gọi SYS thật.

## 2026-12-17 — Đồng bộ theo nhu cầu và màn hình tài khoản SYS (D-019)
- Đồng bộ đầy đủ 06:00 hằng ngày; `POST /api/sys/refresh?page=…` làm mới dữ liệu của trang nếu cũ hơn 15 phút; `GET/PUT /api/sys-account`; thẻ "Tài khoản đồng bộ SYS" ở trang Đồng bộ & Quản trị.
- Migration mới `AddSysCredential` (chỉ tạo bảng).
- Kiểm thử: 234 integration + 5 domain + 97 frontend đạt, frontend build được. CHƯA kiểm tra với SYS thật hay PostgreSQL thật.
- Giới hạn: khi có người bấm lưu, khóa quản trị và mật khẩu đi qua HTTP nếu chưa bật HTTPS; chỉ dùng trên máy/mạng tin cậy.

## 2026-12-17 — Bỏ khóa quản trị ở giao diện (D-020)
- Lưu tài khoản SYS và "Đồng bộ ngay" (`POST /api/sys/sync-now`) dùng quyền như đọc dữ liệu; mật khẩu vẫn mã hóa (khóa từ chuỗi kết nối CSDL).
- Rủi ro: chạy Development với web mở ra mạng LAN thì người cùng mạng đổi được tài khoản đồng bộ.

## 2026-12-17 — Báo cáo One Page từ dữ liệu SYS (D-022)

- Trang `/reports`, API `GET /api/sys/report/one-page` và `.xlsx`; chỉ đọc bản sao dữ liệu SYS, không gọi ghi.
- Kết quả chạy: backend 5 domain + 237 integration đạt; frontend 96 test đạt; build đạt; Docker build lại, API trả dữ liệu thật, file Excel mở được bằng Excel.
- Chưa kiểm thử: thao tác dán vào Word/Outlook.
- Giới hạn: SYS chưa có doanh thu ghi nhận, chỉ tiêu năm, tiến độ theo giai đoạn, báo giá, đào tạo, danh mục ứng dụng; cột Nguyên nhân/Hành động để trống; Excel chỉ có bảng, không có biểu đồ; số YCKH thiếu do API tìm kiếm yêu cầu không trả đủ.
- Cách đếm (PROPOSED, chờ PO xác nhận): xem D-022 trong `documentation/docs/03_DECISION_LOG.md`.
- Bổ sung: phễu YCKH 5 bước (có BG = `ListQuotation` khác rỗng; chốt BG = `IsChotBG` = 1; PROPOSED). Bước "Dự án" chưa làm vì dữ liệu đồng bộ không nối được yêu cầu 2026 sang dự án.
- Ô doanh thu: PO chốt 2026-12-17 dùng tổng tiền thực thu trong năm; chờ API "Tiến độ thu tiền" của SYS.
## 2026-12-18 — Báo cáo One Page: đúng phòng và nguồn Google Sheet (D-024)

- Phạm vi YCKH: chỉ phòng CN và Dân sinh (2026: 120 yêu cầu trong dữ liệu đồng bộ). Doanh thu từ sheet = 37.891.739.774 VNĐ (khớp file 37,89 tỷ).
- Sheet lỗi hoặc không tải được: hiện cảnh báo trên trang, dùng bản cũ nếu có. Backend 239 test, frontend 96 test đạt.
- Còn thiếu: yêu cầu SYS không trả về (cần URL xuất Excel danh sách yêu cầu), chỉ tiêu năm, bảng đào tạo, nhóm nội bộ, bước "Dự án" của phễu.
