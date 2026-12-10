# PROJECT TAKEOVER AUDIT

Ngày: 2026-12-02 · Phạm vi: Giai đoạn A (tiếp nhận) của master prompt. Không commit/push, không gọi SYS, không xóa file.

## 1. Đầu vào đã đọc
`CLAUDE.md` (root + documentation), `documentation/docs/00–17`, `03_DECISION_LOG.md`, `docs/PHASE_01_FOUNDATION_REPORT.md`, `docs/PHASE_01A_MVP_DEMO_REPORT.md`, toàn bộ `ETEK_SYS_API_Integration_Spec_v1.0.0.zip` (6 file; giải nén ngoài repo để kiểm tra), toàn bộ source backend/frontend.

**Không tìm thấy:** file HAR (`*.har` – không có trong repo), workflow n8n gốc, credentials SYS mới. Hệ quả: chỉ 5 endpoint có request contract đầy đủ (token + 4 search/plan); các endpoint HAR còn lại **không có** request body nên không được triển khai.

## 2. Trạng thái trước khi tiếp nhận
| Khu vực | Hiện trạng | Đánh giá |
|---|---|---|
| Backend | .NET 10, 5 project (Domain/Application/Infrastructure/Api/Worker), ~250 dòng, chỉ `/health` và `/` | Khung sạch, đúng ranh giới lớp; **không có** test project, DbSet, migration, SYS client, auth |
| DB | `AppDbContext` rỗng, schema `app` | Chưa có bảng nào |
| Frontend | 10 màn hình Phase 1A, 100% dữ liệu mẫu qua `MockDataService`; 27 test | Hoạt động; không có đường nối tới backend |
| Infra | docker-compose (Postgres, api, web), `.env.example` | Chưa kiểm chứng (Docker không có trên máy) |
| Tài liệu | Spec đầy đủ, D-008…D-014 còn TBD | Nhiều quyết định chặn phân quyền thật |

## 3. Chức năng đang dùng mock
Toàn bộ 10 màn hình demo (dashboard, nhân sự, dự án, giải pháp, task, quá hạn, workload, báo cáo, thông báo, quản trị) đọc từ `MockDataService`/`generate.ts`. Đã **giữ nguyên** ở chế độ `demo`; chế độ `sys` mới là tách biệt, không có fallback.

## 4. Vấn đề kiến trúc / thiết kế dữ liệu phát hiện
1. **Không có danh tính/phân quyền ở backend** (D-014 TBD) → vi phạm quy tắc 16 nếu mở API đọc. Xử lý tạm: API đọc mặc định trả 401 (`Access:AllowAnonymousRead=false`), chỉ bật cho dev; endpoint đồng bộ cần `X-Admin-Key`. **Chưa có role/team scoping** – blocker nghiệp vụ.
2. **Schema response SYS chưa biết** → mirror lưu payload JSON thô + hash; DTO đọc theo tên trường quan sát được, giá trị trạng thái/ngày giữ nguyên dạng chuỗi thô.
3. **Plan item không có ID quan sát được** trong `GetListPlanByProjectId` → không tự bịa khóa; lưu 1 bản ghi / dự án (khóa = SYS ProjectId, payload = mảng).
4. **Ngữ nghĩa trạng thái/ngày chưa được xác nhận** → backend có `DueStateCalculator` (đúng quy tắc, Asia/Ho_Chi_Minh) nhưng **chưa áp dụng cho trường SYS nào**; màn Quá hạn/Task ở chế độ SYS là PARTIAL.
5. Workflow n8n chứa credentials plaintext (đã ghi trong spec) → coi là lộ; không dùng lại.
6. Tính toán ngày/quá hạn của demo đang ở frontend (đã ghi ở báo cáo 1A) – chỉ hợp lệ cho demo.

## 5. Mâu thuẫn tài liệu
| # | Nội dung | Xử lý |
|---|---|---|
| C1 | Spec 11 nói luồng `/token` password-grant "không phải thiết kế auth được chứng thực"; bộ spec 1.0.0 yêu cầu triển khai | Đã triển khai đúng contract đã chụp, đánh dấu **PROVISIONAL**; cần chủ SYS xác nhận phương thức auth |
| C2 | Prompt: Trưởng nhóm "xem các nhóm được phân công" vs D-008 (quan hệ quản lý TBD) | **Không triển khai** phạm vi theo nhóm; chờ D-008 |
| C3 | Spec 05 "giữ 10 màn hình, thay mock bằng dữ liệu thật" vs thực tế chỉ 4 contract | 4 màn có dữ liệu thật; 6 màn PARTIAL có giải thích; không bịa |
| C4 | D-013 stack vẫn "PROPOSED" | Repo đã dùng đúng stack đề xuất; giữ nguyên, đề nghị phê duyệt chính thức |

Không có mâu thuẫn buộc phải dừng toàn bộ; mỗi mục trên đã có cách xử lý bảo thủ. Các quyết định cần phê duyệt được liệt kê ở `FINAL_IMPLEMENTATION_REPORT.md` §8.

## 6. Kết quả kiểm tra baseline (trước thay đổi của giai đoạn này)
`dotnet build` 0 lỗi/0 cảnh báo; frontend build + 27/27 test pass (Phase 1A). Docker, Postgres thật: **NOT VERIFIED**.
