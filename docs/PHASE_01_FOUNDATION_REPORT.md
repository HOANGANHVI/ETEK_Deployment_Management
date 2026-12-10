# PHASE 1 – Foundation Audit & Hardening Report

Ngày: 2026-12-02 · Môi trường: Windows 11, .NET SDK 10.0.403 (cũng có 8.0.424), Node v24.19.0, **Docker không cài**, mạng của shell bash bị hạn chế (NuGet dùng cache cục bộ).

## 1. Cấu trúc trước / sau
- Trước: repo scaffold gồm `src/backend` (Domain, Application, Infrastructure, Api, Worker + 3 thư mục tests chỉ có `.gitkeep`), `src/frontend` (React/Vite), `infra/`, `docs/`, `documentation/`. Không có `CLAUDE.md` ở gốc (chỉ có `documentation/CLAUDE.md`). Chưa phải git repo.
- Sau: cấu trúc giữ nguyên; thêm `CLAUDE.md` gốc (import `@documentation/CLAUDE.md`), `appsettings.Development/Production.json`, `vite-env.d.ts`, `package-lock.json`.
- Solution/namespace/project reference nhất quán với `docs/PROJECT_STRUCTURE.md` (Domain ← Application ← Infrastructure ← Api/Worker). Project test chưa có `.csproj` (chỉ placeholder) nên chưa nằm trong solution.

## 2. Lỗi phát hiện
| # | Lỗi | Mức |
|---|---|---|
| 1 | Api.csproj dùng `Microsoft.NET.Sdk` thay vì `.Web` → `WebApplication` không tồn tại, **build fail** | Blocker |
| 2 | Worker.csproj dùng `Microsoft.NET.Sdk` → thiếu `ILogger<>`, **build fail** | Blocker |
| 3 | Cảnh báo lỗ hổng NU1902/NU1903: `System.Security.Cryptography.Xml/Pkcs 9.0.0` (transitive qua EF Design), `Microsoft.OpenApi 2.0.0` | Cao |
| 4 | Frontend: toàn bộ dependency dùng `"latest"`, không có lockfile → build không tái lập | Trung bình |
| 5 | Frontend: `tsc -b` fail (TS2882) do thiếu khai báo `vite/client` cho import CSS | Blocker |
| 6 | `SysIntegrationOptions` tồn tại nhưng chưa được bind vào DI | Thấp |
| 7 | Worker không đăng ký Infrastructure dù tham chiếu project | Thấp |
| 8 | Compose: Postgres publish ra mọi interface; không có healthcheck cho API; `web` chỉ `depends_on` dạng ngầm | Trung bình |
| 9 | Frontend Dockerfile dùng `npm install` (không tái lập) | Thấp |
| 10 | README ghi `tests/` ở gốc, thực tế ở `src/backend/tests/` | Thấp |
| 11 | `*.tsbuildinfo` sinh ra khi build, chưa được ignore | Thấp |

## 3–4. File đã sửa/thêm và lý do
Không xóa file nào.

| File | Thay đổi | Lý do |
|---|---|---|
| `src/backend/src/…Api/…Api.csproj` | SDK → `Microsoft.NET.Sdk.Web`; `AspNetCore.OpenApi` 10.0.14; ghim `Microsoft.OpenApi 2.12.2` | #1, #3 |
| `src/backend/src/…Worker/…Worker.csproj` | SDK → `Microsoft.NET.Sdk.Worker`; Hosting 10.0.14 | #2 |
| `src/backend/src/…Infrastructure/…Infrastructure.csproj` | EF Core + Design 10.0.4, Npgsql.EFCore.PostgreSQL 10.0.3 (khớp nhau, hết cảnh báo MSB3277), ghim `System.Security.Cryptography.Xml/Pkcs 10.0.14`, thêm `Options.ConfigurationExtensions` | #3, #6 |
| `…Infrastructure/DependencyInjection.cs` | Bind `SysIntegrationOptions` | #6 |
| `…Worker/Program.cs` | Gọi `AddInfrastructure` | #7 |
| `…Api/appsettings.Development.json`, `appsettings.Production.json` (mới) | Logging theo môi trường; Production là scaffold, `AllowedHosts` là placeholder cần thay | 3.5 |
| `src/frontend/package.json` (+ `package-lock.json` mới) | Ghim phiên bản đã cài thay `latest`; `test` dùng `--passWithNoTests` | #4 |
| `src/frontend/src/vite-env.d.ts` (mới) | Khai báo `vite/client` | #5 |
| `src/frontend/Dockerfile` | `npm install` → `npm ci` | #9 |
| `src/frontend/.dockerignore`, `.gitignore` | Thêm `*.tsbuildinfo` | #11 |
| `infra/docker-compose.yml` | Postgres bind `127.0.0.1`; thêm healthcheck API; `web` depends_on `api` có condition | #8 |
| `CLAUDE.md` (mới, gốc) | Import `documentation/CLAUDE.md`, liệt kê tài liệu bắt buộc & lệnh | 3.1 |
| `README.md` | Sửa đường dẫn `tests/` | #10 |

Các gói được chọn theo **phiên bản có trong cache NuGet cục bộ** vì không có mạng để tra bản mới nhất; cần rà lại khi có mạng.

## 5. dotnet restore / build
- `dotnet restore` + `dotnet build ETEK.DeploymentManagement.sln`: ban đầu **2 lỗi** (#1, #2); sau sửa: **0 Warning, 0 Error** (build lại `--no-incremental` cũng sạch).
- `dotnet publish -c Release` cho Api và Worker (mô phỏng bước trong Dockerfile): **thành công**.
- Kiểm tra lỗ hổng bằng `dotnet list package --vulnerable`: **NOT VERIFIED** (không có mạng để truy vấn nguồn advisory); các cảnh báo NU190x đã biến mất khi build.

## 6. Frontend
- `npm install` (0 vulnerabilities), `npm run build` (`tsc -b && vite build`): **PASS** (16 module, dist 220 kB JS).
- `npm test`: không có test nào, thoát code 0 nhờ `--passWithNoTests` (chưa có test thực).
- `vite preview` trả HTTP 200 tại `/`. Dev server (`npm run dev`) và proxy `/api` tới backend: **NOT VERIFIED** (chưa chạy dev server). Chưa có routing thực (react-router-dom đã khai báo nhưng chưa dùng, đúng phạm vi Phase 1).

## 7. Docker
- Docker **không cài** → `docker compose config`, `build`, `up`: **NOT VERIFIED**.
- Kiểm tra thủ công: build context `../src/backend` và đường dẫn Dockerfile `src/ETEK.DeploymentManagement.{Api,Worker}/Dockerfile` khớp cấu trúc; context `../src/frontend` khớp. Đã đọc lại YAML sau chỉnh sửa nhưng **chưa được parser xác nhận**.
- Healthcheck API dùng `bash /dev/tcp` (image aspnet không có curl) — **chưa kiểm chứng** trong container, đã ghi chú trong file.
- Volume `etek_deployment_pgdata` giữ nguyên, không xóa dữ liệu.

## 8. Health check
- API chạy trực tiếp (`dotnet ...Api.dll`, `http://127.0.0.1:18090`): `GET /health` → **200 `Healthy`**; `GET /` → 200 JSON scaffold, `sysIntegrationEnabled=false`.
- Worker chạy: log `ETEK Deployment Management worker scaffold started`, không lỗi DI.
- `/health` hiện chỉ là liveness, **chưa kiểm tra PostgreSQL** (chưa có DB đang chạy; cũng chưa thêm package health check Npgsql).

## 9. Chưa xác minh (NOT VERIFIED)
Docker compose config/build/up; healthcheck trong container; kết nối thực tới PostgreSQL; dev server + proxy; Nginx proxy `/api` và `/health`; quét lỗ hổng gói theo advisory mới nhất; nhóm test .NET (chưa có project test).

## 10. Rủi ro còn lại
- Phiên bản gói phụ thuộc cache cục bộ; Npgsql 10.0.3 nhưng EF 10.0.4 — cần cập nhật đồng bộ khi có mạng.
- TypeScript 7 / Vite 8 / Vitest 5 là các bản major mới; ghim bằng lockfile nhưng cần theo dõi tương thích plugin.
- Chưa có project test .NET; chưa có migration/schema (đúng phạm vi).
- `.env.example`: `ConnectionStrings__Default` dùng host `postgres` (chỉ đúng trong Docker); chạy ngoài Docker phải đổi host. Mật khẩu chỉ là placeholder `CHANGE_ME_LOCAL_ONLY`.
- `AllowedHosts` Production là placeholder, phải đặt trước khi triển khai.
- Chưa có mâu thuẫn tài liệu ↔ code đáng kể; lưu ý duy nhất: D-013 (stack) vẫn "PROPOSED – cần phê duyệt", repo đã dùng đúng stack đề xuất — chờ phê duyệt chính thức, không tự quyết.
- `SysEmployee` trong Domain (đã có sẵn từ scaffold) chứa trường nghiệp vụ chưa được xác minh với API SYS; không sửa/mở rộng trong Phase 1.

## Xác nhận ràng buộc
Không thêm chức năng nghiệp vụ, entity, migration, dữ liệu giả; không kết nối SYS; không có credential thật (đã quét: chỉ có placeholder); không commit/push (thư mục chưa là git repo).

## 11. Kết luận: **PARTIAL**
Backend (restore/build/publish/khởi động/health) và frontend (build/preview) **PASS**. Phần Docker (tiêu chí 4, 5 xác minh bằng công cụ, và chạy container) **NOT VERIFIED** vì máy không có Docker. Cần chạy `docker compose -f infra/docker-compose.yml --env-file .env config` rồi `up --build` trên máy có Docker để chuyển sang PASS.
