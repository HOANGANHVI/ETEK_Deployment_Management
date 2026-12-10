# 02 – SCOPE AND CONSTRAINTS

## In scope
One target department; Department Head/Team Lead/Employee accounts; employees and team reference data; projects, solutions, plans/tasks, status/progress, dates, work diary and planned working time; dashboard, filters, overdue alerts, local notifications, workload reports and sync diagnostics.

## Out of scope
Other departments; full HRM; payroll/leave/recruitment; editing/assigning/approving SYS work; updating progress/reasons/completion dates; performance appraisal or automated employee ranking; AI actions; native mobile app (responsive web is enough initially).

## Read-only definition
SYS business data is read-only. App-local writes are allowed for users/roles, notifications, preferences, sync logs, snapshots, derived metrics and audit logs. No local write may be propagated to SYS.

## Data boundary
All business APIs must enforce target department/team/user scope server-side. UI filtering alone is insufficient.

## TBD constraints
Department ID; SBU ID; team hierarchy; industrial/civil classification; official active employee status; holiday calendar; sync cadence; email/Teams/Zalo provider; hosting/network topology.

## Change control
Adding write-back, other departments, HR functions or external integrations requires a documented change request, impact assessment, approval, updates to baseline/decision log/specs and tests.
