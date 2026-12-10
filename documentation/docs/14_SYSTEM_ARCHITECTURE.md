# 14 – SYSTEM ARCHITECTURE

## Status
Proposed architecture. Inspect existing repository and obtain approval before choosing/replacing frameworks.

## Logical components
Web frontend; backend API; application/domain services; SYS adapters; background sync worker; alert/notification worker; relational DB; notification provider; observability.

## Candidate stack (PROPOSED)
React + TypeScript + Vite; ASP.NET Core Web API; PostgreSQL; EF Core and/or Dapper (choose consistently); hosted service or dedicated worker; Docker Compose initially. Confirm against repository and deployment constraints.

## Boundaries
Presentation; Application/use cases; Domain rules; Infrastructure/persistence; SYS integration; Background workers. UI never calls SYS directly. Typed DTOs isolate source payloads from internal models.

## Read-only enforcement
Dedicated SYS client with only approved read/search operations. No generic arbitrary proxy. No write endpoint implementation. Add tests/static audit for forbidden methods. Credentials server-side.

## Workers
Sync scheduler; domain sync jobs; alert evaluator; notification dispatcher; scheduled report worker. All idempotent and restart-safe.

## Security
SSO if available, otherwise secure local identity; backend RBAC/data scope; TLS; secret manager; login rate limiting; audit role/config changes; no secrets in frontend.

## Approval required
Hosting/network path; SSO/local auth; email/Teams/Zalo; worker topology; backup/restore; availability and retention objectives.
