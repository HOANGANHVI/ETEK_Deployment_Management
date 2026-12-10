# ETEK Deployment Management – Documentation Pack
Version 1.0.0 | Baseline 2026-11-19 | Vietnamese

Bộ tài liệu tham chiếu chính thức cho Claude Code và nhóm triển khai.

## Baseline
- Phạm vi: Phòng Triển khai Dự án Công nghiệp và Dân sinh בלבד.
- SYS là nguồn dữ liệu nghiệp vụ gốc.
- Ứng dụng mới chỉ đọc dữ liệu SYS; tuyệt đối không ghi ngược dữ liệu nghiệp vụ.
- Trưởng phòng, Trưởng nhóm và Nhân viên đều có tài khoản.
- Nhân viên xem công việc và nhận nhắc việc; mọi cập nhật tiến độ vẫn thực hiện trên SYS.
- Ứng dụng có database riêng để lưu bản sao dữ liệu, lịch sử, tài khoản, phân quyền, thông báo và chỉ số dẫn xuất.

## Danh mục
- `CLAUDE.md`: quy tắc bắt buộc cho Claude Code.
- `docs/00_PROJECT_BASELINE.md`: baseline dự án.
- `docs/01_PRODUCT_REQUIREMENTS.md`: PRD.
- `docs/02_SCOPE_AND_CONSTRAINTS.md`: phạm vi và giới hạn.
- `docs/03_DECISION_LOG.md`: quyết định và vấn đề còn mở.
- `docs/04_FUNCTIONAL_SPECIFICATION.md`: đặc tả chức năng.
- `docs/05_USER_ROLES_AND_PERMISSIONS.md`: phân quyền.
- `docs/06_DASHBOARD_SPECIFICATION.md`: dashboard.
- `docs/07_EMPLOYEE_MANAGEMENT_SPEC.md`: nhân sự.
- `docs/08_PROJECT_TASK_MONITORING_SPEC.md`: dự án, giải pháp, công việc.
- `docs/09_OVERDUE_AND_ALERT_SPEC.md`: trễ hạn và cảnh báo.
- `docs/10_WORKLOAD_AND_REPORTING_SPEC.md`: workload và báo cáo.
- `docs/11_SYS_API_INTEGRATION_SPEC.md`: tích hợp SYS.
- `docs/12_DATA_MODEL_SPECIFICATION.md`: mô hình dữ liệu.
- `docs/13_DATA_SYNC_AND_HISTORY_SPEC.md`: đồng bộ và lịch sử.
- `docs/14_SYSTEM_ARCHITECTURE.md`: kiến trúc.
- `docs/15_UI_UX_DESIGN_GUIDELINES.md`: UI/UX.
- `docs/16_TESTING_AND_ACCEPTANCE.md`: kiểm thử/nghiệm thu.
- `docs/17_DEPLOYMENT_AND_OPERATIONS.md`: triển khai/vận hành.
- `docs/CHANGELOG.md`: lịch sử cập nhật.

## Evidence labels
CONFIRMED = quyết định người dùng đã chốt; OBSERVED = xuất hiện trong HAR/workflow nhưng cần kiểm chứng live; PROPOSED = đề xuất thiết kế; TBD = chưa xác minh; NOT_SUPPORTED = ngoài phạm vi.

## Thứ tự đọc
Đọc `CLAUDE.md`, baseline/scope/decision log, tài liệu chức năng liên quan, sau đó API/data, architecture/UI, testing/deployment.

**Cảnh báo:** HAR/workflow chỉ là bằng chứng khảo sát. Không xem đó là API contract chính thức. Không đưa credential/token/password/client secret vào source control hoặc tài liệu.
