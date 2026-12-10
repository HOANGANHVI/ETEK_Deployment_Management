# 00 – PROJECT BASELINE
**Product:** ETEK Deployment Management | **Version:** 1.0.0 | **Date:** 2026-11-19

## Purpose
Ứng dụng web độc lập để quản lý góc nhìn nhân sự và giám sát công việc của **Phòng Triển khai Dự án Công nghiệp và Dân sinh**. Tập trung vào ai đang làm gì, dự án/công việc nào sắp đến hạn hoặc trễ, workload và nhắc việc tự động.

## Scope
Chỉ một phòng ban mục tiêu. Không làm HRM toàn công ty. Người dùng: Trưởng phòng, Trưởng nhóm, Nhân viên; có thêm System Admin cho quản trị kỹ thuật.

## Source of truth and read-only
SYS là nguồn gốc cho nhân sự, nhóm, dự án, giải pháp, kế hoạch, trạng thái, tiến độ và nhật ký. Ứng dụng chỉ đọc SYS. Cấm ghi ngược dữ liệu nghiệp vụ: không tạo/sửa/xóa/giao việc/đổi trạng thái/đổi người phụ trách/đổi ngày hạn. Nhân viên tiếp tục cập nhật công việc trên SYS.

Ứng dụng được ghi dữ liệu nội bộ: tài khoản, role mapping, notification, read state, preferences, sync logs, snapshots, audit logs và derived metrics.

## Modules
1. Dashboard tổng quan.
2. Quản lý nhân sự (read-only).
3. Dự án và giải pháp.
4. Giám sát công việc.
5. Công việc trễ và cảnh báo.
6. Khối lượng công việc.
7. Nhắc việc và báo cáo.
8. Quản trị và đồng bộ.

## User scopes
- Department Head: toàn phòng.
- Team Lead: nhóm được phân công.
- Employee: dữ liệu liên quan bản thân.
- System Admin: quản trị kỹ thuật; không mặc nhiên có quyền xem nghiệp vụ.

## Business principles
- Tính ngày trễ ở backend, timezone `Asia/Ho_Chi_Minh`.
- Không coi mọi `InternalStatus != OK` là trễ.
- Tách kế hoạch khỏi nhật ký thực tế.
- Dùng stable SYS IDs, không dùng tên làm khóa.
- Không đánh giá hiệu suất chỉ bằng số việc trễ/số giờ.
- Chỉ số phải drill-down về bản ghi nguồn và hiển thị thời điểm đồng bộ.

## Phases
Phase 1: sync, auth/RBAC, employee/project/task views, dashboard, overdue and reminders.
Phase 2: work diary, planned-vs-actual, workload and advanced reports.
Phase 3: trend/risk analytics and AI summaries based on verified metrics.

## TBD
Roster chính thức; department/team IDs; quan hệ quản lý; industrial/civil classification; API contracts/pagination; status semantics; date fields; work calendar; notification provider; hosting/SSO.
