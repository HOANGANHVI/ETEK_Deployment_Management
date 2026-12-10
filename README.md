# ETEK Deployment Management

Ứng dụng theo dõi và giám sát công việc của **Phòng Triển khai Dự án Công nghiệp và Dân sinh**.

## Project scaffold

| Layer | Technology | Status |
|---|---|---|
| Frontend | React + TypeScript + Vite | Scaffold |
| Backend API | ASP.NET Core Web API (.NET 10) | Scaffold |
| Background Worker | .NET Worker Service (.NET 10) | Scaffold |
| Database | PostgreSQL | Compose service configured |
| Persistence | EF Core + Npgsql | Proposed baseline; verify package versions |
| Local environment | Docker Compose | Scaffold |

Các công nghệ trên là lựa chọn kỹ thuật đề xuất để khởi tạo cấu trúc, chưa thay thế các quyết định TBD trong `documentation/docs/14_SYSTEM_ARCHITECTURE.md`.

## Business safety boundaries

- SYS là nguồn dữ liệu nghiệp vụ gốc; tích hợp chỉ đọc.
- Không tạo API ghi ngược SYS, không cập nhật tiến độ/phân công/trạng thái/ngày tháng trên SYS.
- Nhân viên tiếp tục cập nhật công việc trên SYS.
- Không gọi SYS trực tiếp từ trình duyệt.
- Không đưa credential/token/password vào source control.
- Chưa xác minh API contract thì chỉ tạo adapter/interface và fixture giả lập; không đoán request/response.
- Đọc `documentation/CLAUDE.md` và toàn bộ baseline liên quan trước khi triển khai nghiệp vụ.

## Repository layout

- `src/backend/` – API, Application, Domain, Infrastructure, Worker.
- `src/frontend/` – React application.
- `src/backend/tests/` – backend unit/integration tests (hiện mới có placeholder); frontend tests đặt cạnh code trong `src/frontend/src`.
- `infra/` – Docker, database bootstrap và deployment.
- `documentation/` – bộ tài liệu baseline v1.0.

## Quick start (Docker)

1. Copy `.env.example` thành `.env`, cập nhật các giá trị local.
2. Chạy `docker compose -f infra/docker-compose.yml --env-file .env up --build`.
3. Frontend: `http://localhost:5173`
4. API: `http://localhost:8080`
5. Health endpoint: `http://localhost:8080/health`

Compose hiện là cấu hình khởi tạo/dev, chưa phải production hardening.

## Run without Docker

### Backend
Mở `src/backend/ETEK.DeploymentManagement.sln` bằng Visual Studio hoặc chạy project API bằng .NET 10 SDK. Cấu hình `ConnectionStrings__Default` và `SysIntegration__BaseUrl` bằng environment variables.

### Frontend
```bash
cd src/frontend
npm install
npm run dev
```

## First implementation milestones

1. Xác minh SYS authentication, API contracts, paging và quyền truy cập.
2. Hoàn thiện domain model + database migrations.
3. Hoàn thiện read-only SYS adapters và sync pipeline.
4. Implement authentication/RBAC và mapping user ↔ SYS employee.
5. Xây dashboard, employee/project/task views.
6. Alert evaluation, notification delivery, reports.
7. Integration tests, observability, backup/restore và deployment.

Không coi scaffold này là sản phẩm đã hoàn thiện hoặc API SYS đã được xác minh.
