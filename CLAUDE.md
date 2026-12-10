# CLAUDE.md (repository root)

File này để Claude Code tự động nạp quy tắc dự án. Nội dung gốc nằm ở `documentation/CLAUDE.md` và được import bên dưới; không sao chép để tránh lệch phiên bản.

@documentation/CLAUDE.md

## Tài liệu bắt buộc đọc trước khi triển khai nghiệp vụ
- `README.md`, `docs/PROJECT_STRUCTURE.md`, `docs/DEVELOPMENT_STATUS.md`
- `documentation/docs/00_PROJECT_BASELINE.md`, `02_SCOPE_AND_CONSTRAINTS.md`, `03_DECISION_LOG.md`, `14_SYSTEM_ARCHITECTURE.md`
- Spec nghiệp vụ liên quan trong `documentation/docs/`

## Lệnh thường dùng
- Backend: `dotnet restore|build src/backend/ETEK.DeploymentManagement.sln`
- Frontend: `cd src/frontend && npm ci && npm run build`
- Docker dev: `docker compose -f infra/docker-compose.yml --env-file .env up --build`

## Nhắc nhanh
SYS chỉ đọc; không secret trong repo; không đoán API/field SYS; xung đột tài liệu thì dừng và hỏi.
