# 04 – FUNCTIONAL SPECIFICATION

## Navigation
Dashboard; Nhân sự; Dự án & Giải pháp; Công việc; Công việc trễ; Khối lượng; Thông báo; Báo cáo; Quản trị (admin only).

## Shared list behavior
Search, date range, status, employee/team (within role scope), project/solution, sort, server pagination, clear filters, permitted export. Detail screens show SYS ID, last sync, freshness, linked records and missing-data warnings.

## Employee journey
Login → personal dashboard → inspect own tasks/projects/due dates → receive reminders → update work in SYS → next sync refreshes local view and alerts. No local progress form.

## Team Lead journey
Login → team dashboard → review due/overdue → drill into employee/project/task → receive escalations → read-only report.

## Department Head journey
Login → department overview → review risks and workload → drill by team/employee/project/solution → receive consolidated alerts and scheduled reports.

## Admin journey
Configure secure SYS connection → inspect sync jobs → review data-quality errors → manage app accounts/roles → configure schedules/thresholds/provider → audit logs.

## UI states
No records: show no matching records. Failed sync: retain last good data and show stale timestamp. Missing due date: unscheduled/insufficient data. Missing employee mapping: unmapped. Unauthorized: 403. SYS outage: serve last known data with freshness warning.

## Global filters
Date range, team, employee, project, solution, source status, derived due state and category only when verified/configured. Every filter respects user scope.
