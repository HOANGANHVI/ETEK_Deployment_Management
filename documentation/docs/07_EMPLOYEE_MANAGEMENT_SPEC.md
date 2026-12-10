# 07 – EMPLOYEE MANAGEMENT SPECIFICATION

## Purpose
Read-only directory and work-centric profile for the target department.

## Directory fields (when verified)
SYS employee ID, employee code, display name, department/group IDs and names, position if available/authorized, source updated time, app account mapping state.

## Filters
Team/group, name/code, has open tasks, has overdue tasks, workload band (Phase 2), mapping status.

## Employee detail
Basic directory info; projects; solutions; open tasks; upcoming due dates; overdue tasks; completed history; work diary; planned workload; notifications.

## Identity
Use stable EmployeeId/equivalent. EmployeeCode may be secondary key if confirmed stable. Display name is not a key.

## Team membership
Authoritative source is TBD. Do not infer team membership from current task assignments. If SYS lacks it, use an approved local mapping with effective dates and audit history.

## Read-only
No edit profile, assign task, update progress, delay reason or completion date. Allowed local actions: mark notification read, update notification preferences. SYS deep link only after route/access verified.

## Data quality
Flag missing app mapping, task employee absent from verified roster, missing team, duplicate IDs and stale records. Combo results are not assumed to be official headcount.
