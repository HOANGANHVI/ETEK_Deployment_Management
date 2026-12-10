# 12 – DATA MODEL SPECIFICATION

## Principles
Own PostgreSQL database (proposed); stable external IDs; separate source mirror, snapshots, derived metrics and app-owned data; preserve history; UTC technical timestamps and VN business-date calculation.

## Proposed entities
- `sys_employee`: internal PK, sys_employee_id unique, employee_code, display_name, department/group IDs, payload_hash, source_updated_at, last_synced_at, mapping_verified.
- `app_user`: id, username/email, password_hash or external identity subject, enabled, timestamps.
- `app_user_role`: user_id, role_code, scope_type, scope_external_id, effective dates.
- `app_user_employee_mapping`: user_id, sys_employee_id, verified_by/at.
- `sys_project`: sys_project_id unique, code/name/customer/department/category/status/progress/planned and actual dates, payload hash, last sync.
- `sys_solution`: sys_solution_id unique, code/name/project/responsible employee/status/planned and actual dates/source late flag.
- `sys_task`: sys_task_id unique, project/solution/responsible IDs, title, source status/internal status, progress, planned dates, actual completion, source updated, last sync.
- `sys_work_diary_entry`: optional source entry ID, employee/project IDs, work date, duration value/unit, done, percent, hash, sync time.
- `sys_planned_working_time`: employee/plan IDs, work date, estimate value/unit, holiday flag, sync time.
- `sync_run`: source key, start/end, status, pages/records counts, error summary.
- `source_snapshot`: entity type, external ID, captured time, payload hash, sanitized normalized JSON, change summary.
- `derived_task_state`: task ID, evaluated time, due state, delay calendar days, rule version, input snapshot.
- `notification`: unique alert key, recipient, source task, rule, title/message, created/sent/read/delivery/resolved.
- `notification_preference`: user, channel, enabled, quiet hours.
- `app_audit_log`: actor, action, target, time, redacted metadata.

## Relationships
Employee → tasks/diary/planned time; Project → tasks/solutions; Solution → related tasks only if source relationship exists; User ↔ SYS employee mapping; User → notifications; source entities → snapshots.

## Indexes
Unique external IDs; task by responsible employee/due date; task by project; solution by project/responsible; diary/planned time by employee/date; notification by recipient/read/created; snapshot by entity/external ID/time.

## Unknowns
Exact task schema, source entry IDs, duration units, foreign keys and retention are TBD. Do not fabricate relationships or purge history before policy approval.
