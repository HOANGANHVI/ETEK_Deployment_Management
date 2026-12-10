# Development status

Status at scaffold creation: **STRUCTURE ONLY**.

- [x] Repository folders and project skeleton
- [x] React/Vite entry point and initial landing page
- [x] .NET solution with Domain/Application/Infrastructure/API/Worker projects
- [x] PostgreSQL + Docker Compose development scaffold
- [x] Documentation baseline included
- [ ] Authentication and server-side RBAC
- [ ] Verified SYS auth and endpoint contracts
- [ ] Database entities and migrations
- [ ] Sync jobs and source snapshots
- [ ] Dashboard and feature screens
- [ ] Overdue rules and notifications
- [ ] Automated tests and production deployment hardening

No production data, real credentials, or SYS write integration is included.

## Phase 1A – MVP demo (2026-12-02)
- [x] Frontend demo chạy trên SAMPLE DATA (mock service), 10 màn hình, không gọi SYS/backend nghiệp vụ.
- Chi tiết: `docs/PHASE_01A_MVP_DEMO_REPORT.md`. Backend/DB/auth/RBAC thật vẫn chưa thực hiện.

## Phase 1B – SYS read-only integration (2026-12-02) – BLOCKED_ON_CREDENTIALS for live
- [x] SYS client chỉ-đọc (5 contract đã chụp), đồng bộ idempotent, mirror + migration, API đọc, Worker, chế độ UI `sys` không fallback.
- [x] Tests: backend 79/79 (HTTP mock + SQLite), frontend 50/50.
- [ ] Live SYS: **0 cuộc gọi, 0 bản ghi thật** – cần credentials mới + xác nhận `DepartmentId`/`SbuId`.
- [ ] Migration chưa áp dụng lên PostgreSQL thật. [ ] Auth/RBAC backend (D-014, D-008). [ ] Endpoint HAR (nhân sự, plans, working time, work diary) – thiếu request contract.
- Chi tiết: `docs/FINAL_IMPLEMENTATION_REPORT.md`, `PHASE_01B_REAL_SYS_INTEGRATION_REPORT.md`, `SYS_*.md`.

## Phase 2 – Live SYS (2026-12-02)
- [x] Đọc/đồng bộ dữ liệu SYS thật (chỉ đọc): 34 dự án, 297 giải pháp, 721 yêu cầu KH, 34 kế hoạch (1.335 mục) → hiển thị trên UI chế độ SYS qua API (host tạm + SQLite).
- [x] Ánh xạ sửa theo response thật; backend 113/113, frontend 52/52.
- [ ] **PostgreSQL**: BLOCKED (không có quyền truy cập). [ ] SSO/OIDC, mapping Team Lead: BLOCKED. [ ] Endpoint HAR: thiếu contract.
- Chi tiết: `docs/PHASE_2_ACCEPTANCE_REPORT.md`.

### Phase 2 – cập nhật PostgreSQL (2026-12-02)
- [x] PostgreSQL 16.15 local, DB trống `etek_dev`: 2 migration áp thành công; đồng bộ thật 1.086 bản ghi; lần 2 idempotent (0 mới/0 đổi); SYS lỗi giữ nguyên dữ liệu; Worker chạy theo lịch; API + UI hiển thị dữ liệu thật.
- [ ] SSO/OIDC và mapping Team Lead vẫn BLOCKED; endpoint HAR vẫn thiếu contract.

### Phase 2 – cập nhật: tình trạng & nhân sự (2026-12-02)
- [x] Tình trạng trễ/xong/chưa xong (quy tắc TẠM THỜI, `docs/STATUS_RULES_PROVISIONAL.md`) cho dự án, giải pháp, mục kế hoạch; trang Theo dõi công việc và Công việc quá hạn.
- [x] Màn Nhân sự suy ra từ dữ liệu SYS (142 người), không phải roster.
- [ ] Nhân sự chính thức, trạng thái làm việc, Team Lead mapping, Workload/Work Diary: cần HAR hoặc file CSV.
