# 17 – DEPLOYMENT AND OPERATIONS

## Environments
Development, Test/UAT, Production. Environment-specific SYS URLs and credentials. Never point tests to production without approval.

## Configuration
DB connection; SYS base URL/auth; notification provider; signing/encryption keys; allowed origins; sync schedules; alert thresholds; timezone default `Asia/Ho_Chi_Minh`. `.env.example` contains placeholders only.

## Deployment
Docker Compose is proposed pending hosting approval. Expected services: frontend/web, backend API, sync/notification worker, PostgreSQL, optional reverse proxy. Do not expose DB/worker ports publicly.

## Health
API liveness/readiness; DB health; worker heartbeat; last successful sync per domain; notification queue health.

## Backup/recovery
Automated DB backups, periodic restore tests, approved RPO/RTO, retention policy for snapshots/notifications.

## Monitoring
API latency/errors; sync duration/pages/failures; SYS auth errors; notification failures/queue backlog; DB storage; stale-data age.

## Security operations
Rotate exposed credentials; least-privilege read-only SYS identity; TLS; restrict admin access; audit role/config changes; redact logs; patch dependencies/images.

## Runbooks
SYS unavailable; token invalid; partial sync; pagination loop; duplicate data; notification provider down; DB restore; employee/team mapping correction; stale dashboard.

## Release checklist
Migrations reviewed; backup verified; secrets configured; health checks; sync smoke test; role tests; read-only audit; notification test; rollback plan.
