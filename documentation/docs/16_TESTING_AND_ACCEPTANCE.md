# 16 – TESTING AND ACCEPTANCE

## Test layers
Unit: due date, status mapping, alert dedupe, workload math, scope. Integration: repositories, SYS adapters, paging, sync. API: auth/RBAC/filter. UI: role journeys/read-only controls. Security: IDOR, privilege escalation, secret leakage. Operations: restart recovery, sync/notification failure.

## Critical date tests
Due yesterday/open → overdue; due today/open → due today; tomorrow/open → not overdue; completed before/on due → on time; after due → late; missing due → unscheduled; unknown status → unclassified; cancelled/closed only after mapping; timezone midnight correct.

## Alert tests
Repeated sync no duplicate; due date changed supersedes; completion resolves; missing recipient admin warning; provider retry bounded; read state never changes SYS.

## Authorization tests
Head cannot access other department; Team Lead cannot access another team; Employee cannot access colleague; changing client employee ID cannot bypass scope; Admin has no implicit business visibility.

## Sync tests
All pages fetched; failed page marks incomplete; incomplete run does not erase last good data; repeat payload no duplicate; unknown fields safe; secrets redacted.

## Read-only acceptance
Audit code and tests for SYS write methods; browser calls only app backend; backend calls only approved SYS read/search endpoints; local notification actions affect only app DB.

## Phase 1 acceptance
Login; role scopes; verified department/team configuration; employee/project/solution/task sync; sync health; drill-down dashboard; overdue tests; automated reminders/escalations; no SYS writes; docs and test evidence delivered.

## Evidence
Record date, build, environment, test cases/results, defects, exceptions and sign-off.
