# Project structure and ownership

## Backend
- Domain: business concepts/rules, framework-independent.
- Application: use cases, ports, DTOs, validation.
- Infrastructure: PostgreSQL, EF Core, SYS read adapters, notifications.
- Api: HTTP endpoints, authentication, RBAC, API contracts.
- Worker: scheduled sync, overdue evaluation, notification dispatch.

## Frontend
- `app`: application shell, route composition and providers.
- `features`: business modules grouped by feature.
- `shared`: reusable UI, API client, types and utilities.

## Tests
- Domain.Tests: domain rule tests.
- Application.Tests: use case and policy tests.
- IntegrationTests: database and adapter contract tests.
- Frontend tests live beside feature code or in `src/frontend/src`.

## Boundaries
- Frontend -> Application-facing API only.
- API/Worker -> Application -> Domain.
- Infrastructure implements Application ports.
- SYS adapter is read-only and isolated.
