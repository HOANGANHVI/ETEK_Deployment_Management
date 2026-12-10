# CLAUDE.md – Mandatory Project Instructions

## Mission
Implement ETEK Deployment Management for Phòng Triển khai Dự án Công nghiệp và Dân sinh, following `/docs`.

## Non-negotiable rules
1. SYS is the source of truth for employee, organization, project, solution, plan, task and work-diary business data.
2. SYS integration is strictly read-only. Never create/update/delete/assign/approve/close or otherwise mutate SYS business records.
3. All Department Head, Team Lead and Employee users have accounts with role-scoped visibility.
4. Employees do not update progress, reasons, completion dates or work logs in this app. They continue to update SYS.
5. Local app data may include accounts, role mappings, notification preferences/read state, sync logs, snapshots and derived metrics.
6. Never invent API fields, status meanings, team hierarchy, employee status or date semantics. Mark unknowns TBD and request evidence.
7. Use stable SYS IDs. Never join entities by display name when an ID exists.
8. Backend owns date/overdue calculations; use `Asia/Ho_Chi_Minh`.
9. Do not equate `InternalStatus != OK` with overdue.
10. Separate planned workload from actual work diary.
11. Do not rank or judge employees by raw task count, overdue count or hours.
12. Implement complete pagination, idempotent sync, bounded retry and visible sync failures.
13. No secrets in code, docs, logs, frontend or commits. Use environment/secret manager.
14. Never copy credentials from the exported n8n workflow. Treat exposed credentials as requiring owner review/rotation.
15. Do not delete history or make destructive migrations without approval.
16. Enforce authorization in backend APIs, not only UI.
17. Update docs and tests with every material behavior change.

## Evidence
CONFIRMED: approved decision. OBSERVED: seen in HAR/workflow, live semantics unverified. PROPOSED: design proposal. TBD: unknown. NOT_SUPPORTED: out of scope.

## Workflow
Before coding: inspect repository/branch; read relevant docs; summarize current state, assumptions, blockers and plan.
During coding: small increments; typed DTOs; isolate SYS adapters; test business rules; structured redacted logs.
Before completion: run tests; report exact results; verify role scopes, pagination, retry, dates and absence of SYS write calls; update docs/changelog; list limitations.

## Architecture guidance
Separate Presentation, Application, Domain, Infrastructure, SYS Integration and Background Workers. Frontend calls only the app backend, never SYS directly.

## Definition of done
Feature behavior matches spec; backend authorization works; data mapping is verified; loading/empty/error/stale states exist; tests pass; docs updated; no SYS business write behavior.

## Conflicts
If documents conflict, stop the affected implementation, identify sections, explain impact, propose resolution and wait for approval. Record approved changes in `03_DECISION_LOG.md`.
