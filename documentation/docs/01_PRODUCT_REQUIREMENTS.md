# 01 – PRODUCT REQUIREMENTS DOCUMENT

## Vision
Một màn hình đáng tin cậy để Trưởng phòng/Trưởng nhóm giám sát nhân sự và tiến độ triển khai, đồng thời giúp nhân viên chủ động theo dõi việc của mình. Ứng dụng là monitoring layer, không phải hệ thống giao việc thứ hai.

## Problems
Dữ liệu hiện nằm ở nhiều màn hình SYS: employee selectors, projects, solutions, plans/tasks và work diary. Quản lý cần tổng hợp trách nhiệm, hạn công việc, nguy cơ trễ, phân bổ nguồn lực.

## Goals
G1 đồng bộ dữ liệu phòng; G2 role-specific dashboards; G3 xác định due/overdue nhất quán; G4 nhắc người phụ trách và cấp quản lý; G5 phân tích planned/actual workload khi dữ liệu đủ; G6 giữ lịch sử; G7 truy vết chỉ số về source records.

## Non-goals
Không thay SYS; không cập nhật công việc; không HRM/payroll/leave/recruitment; không mở rộng toàn công ty; không chấm điểm/kỷ luật tự động; không AI tự quyết định hoặc sửa dữ liệu.

## Functional requirements
| ID | Requirement | Priority |
|---|---|---|
| FR-001 | Đồng bộ nhân viên và tổ chức từ SYS | Must |
| FR-002 | Đồng bộ project, solution, plan/task thuộc phạm vi | Must |
| FR-003 | Đồng bộ work diary và planned time khi API xác minh | Should |
| FR-004 | Dùng stable SYS IDs | Must |
| FR-005 | Tài khoản riêng cho mỗi người dùng | Must |
| FR-006 | RBAC + data scope ở backend | Must |
| FR-007 | Dashboard theo vai trò, drill-down | Must |
| FR-008 | Employee directory/work profile read-only | Must |
| FR-009 | Project/solution/task list and detail | Must |
| FR-010 | Due/overdue calculation backend | Must |
| FR-011 | Phân biệt overdue với non-OK khác | Must |
| FR-012 | Tạo nhắc việc tự động | Must |
| FR-013 | Escalation cho Team Lead/Department Head | Must |
| FR-014 | Local notification read state | Must |
| FR-015 | Sync health/freshness | Must |
| FR-016 | Snapshot/history | Must |
| FR-017 | Planned workload view | Should |
| FR-018 | Actual diary view | Should |
| FR-019 | Weekly/monthly reports | Should |
| FR-020 | AI summaries on verified metrics | Later |
| FR-021 | Không có SYS business write-back | Must |

## Non-functional requirements
NFR-001 backend authorization; NFR-002 timezone VN; NFR-003 idempotent sync; NFR-004 complete pagination; NFR-005 bounded retry; NFR-006 secrets externalized; NFR-007 redact logs; NFR-008 freshness metadata; NFR-009 loading/empty/error/stale UI; NFR-010 versioned migrations; NFR-011 configurable retention; NFR-012 no frontend-only authorization; NFR-013 background workers independent of browser; NFR-014 health/structured logs.

## Success criteria
Role access works; all supported pages are synced; every task metric traces to SYS ID; overdue results reproducible; reminders run without active browser; no SYS mutation; incomplete data is clearly marked.

## Dependencies and risks
Need permitted SYS credentials/scopes, verified department/team identifiers, API semantics, notification provider and work calendar. Risks: API contracts may differ from HAR, combo lists may not be official roster, diary may be incomplete, status/date meaning may be ambiguous, pre-launch history unavailable.
