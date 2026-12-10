# IMPLEMENTATION PROGRESS

Cập nhật: 2026-12-02. Ký hiệu: ✅ xong và đã kiểm thử · 🟡 xong một phần/PROVISIONAL · ⛔ bị chặn (lý do) · ❌ không làm.

## Giai đoạn A – Tiếp nhận
✅ Đọc toàn bộ tài liệu + source · ✅ `PROJECT_TAKEOVER_AUDIT.md` · ✅ không viết lại dự án (giữ cấu trúc hiện tại).

## Giai đoạn B – Tích hợp SYS API
| # | Hạng mục | Trạng thái |
|---|---|---|
| 1 | Authentication `/token` | 🟡 đúng contract đã chụp, test HTTP mock; response shape chưa xác nhận; live ⛔ (chưa có credentials mới) |
| 2 | Project Search | 🟡 mock-tested, live ⛔ |
| 3 | Solution Search | 🟡 mock-tested, live ⛔ |
| 4 | Project Plan Detail | 🟡 mock-tested; `DateStart/DateEnd=null` PROVISIONAL; live ⛔ |
| 5 | Customer Requirement Search | 🟡 mock-tested, live ⛔ |
| 6 | Plans Search | ⛔ không có request contract |
| 7 | Planned Working Time | ⛔ không có request contract |
| 8 | Work Diary | ⛔ không có request contract |
| 9 | Actual Working Time | ⛔ không có request contract |
| 10 | Employee & Organization | ⛔ không có request contract; D-008 TBD |

## Giai đoạn C – Đồng bộ & CSDL
✅ Bảng `sys_record`, `sys_record_revision`, `sync_run` + migration `InitialSysMirror` (chỉ CREATE; **chưa áp dụng lên Postgres thật**) · ✅ upsert theo SYS Id, idempotent, không xóa, lỗi không ghi đè dữ liệu tốt · ✅ trạng thái từng dataset/lần chạy · ✅ lỗi đã làm sạch · ✅ Worker định kỳ · ✅ chống chạy trùng (trong tiến trình) · 🟡 khóa phân tán nhiều instance chưa có.

## Giai đoạn D – Giao diện
✅ Chế độ `demo` giữ nguyên 10 màn hình · ✅ Chế độ `sys`: Tổng quan nguồn, Dự án (+chi tiết, plan), Giải pháp, Yêu cầu KH, Đồng bộ & Quản trị — có loading/empty/error/permission(401)/stale, tìm kiếm + phân trang phía server, nhãn **SYS DATA** + thời điểm đồng bộ gần nhất · 🟡 Nhân sự, Task, Quá hạn, Workload/Work Diary, Báo cáo, Thông báo ở chế độ SYS là trang PARTIAL có giải thích (thiếu contract) · ❌ sort theo cột ở chế độ SYS (server chỉ sắp theo mã) · ❌ KPI→danh sách chi tiết ở chế độ SYS (không có KPI nghiệp vụ nào được tính vì chưa xác nhận ngữ nghĩa).

## Giai đoạn E – Kiểm thử
| Hạng mục | Kết quả |
|---|---|
| Backend build | ✅ 0 lỗi; 2 cảnh báo NU1903 (gói SQLite **chỉ dùng cho test**) |
| Backend unit (Domain) | ✅ 5/5 |
| Backend integration (HTTP mock + SQLite + API) | ✅ 74/74 |
| Kiểm tra đột biến (idempotency, retry bị chặn) | ✅ test bắt được lỗi đã cố ý chèn; source đã hoàn tác |
| Frontend typecheck / build | ✅ |
| Frontend test | ✅ 50/50 (27 cũ + 23 mới cho chế độ SYS) |
| Quét tĩnh lời gọi ghi tới SYS | ✅ không có PUT/DELETE/PATCH; POST duy nhất = client allow-list + `/token` |
| Trình duyệt thật (Edge headless) | 🟡 chế độ SYS: chụp trang lỗi-backend và trang PARTIAL; **chưa** thấy dữ liệu thật/mirror trong trình duyệt |
| API chạy thật + PostgreSQL | ⛔ chưa chạy: không có thông tin đăng nhập Postgres (máy có dịch vụ PostgreSQL 16 nhưng không đoán mật khẩu/không đụng CSDL của người dùng); Docker không có |
| Live SYS | ⛔ chưa chạy (không credentials). Test tự động không bao giờ gọi live |
| Mất kết nối SYS | ✅ ở mức mock: retry có giới hạn → lỗi `Transient` hiển thị; UI hiển thị lỗi backend |

## Giai đoạn F – Tài liệu
✅ `PROJECT_TAKEOVER_AUDIT`, `SYS_API_CONTRACT_AUDIT`, `SYS_INTEGRATION_DESIGN`, `SYS_FIELD_MAPPING`, `SYS_SYNC_STATUS`, `IMPLEMENTATION_PROGRESS`, `FINAL_IMPLEMENTATION_REPORT`, `PHASE_01B_REAL_SYS_INTEGRATION_REPORT`; cập nhật `DEVELOPMENT_STATUS.md`, `.env.example`.
