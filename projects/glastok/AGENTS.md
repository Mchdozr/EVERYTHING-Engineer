# AGENTS.md

## Cursor Cloud specific instructions

### Overview
GlastokDemo is a .NET 10 stock management system with:
- **EstokDemo.API** — ASP.NET Core Web API (port 5015)
- **EstokDemo.Blazor** — Blazor Server frontend (port 5112)
- **SQL Server** — database (Docker container, port 1433)

### Prerequisites (already installed by update script)
- .NET 10 SDK (`/usr/share/dotnet/dotnet`) — moved from .NET 8 in OPS-17; the environment update script must install the 10.0 SDK
- Docker (with fuse-overlayfs + iptables-legacy for nested container support)

### Required Environment Variables (injected as secrets)
- `SA_PASSWORD` — SQL Server SA password
- `JWT_SECRET_KEY` — JWT signing key (must be ≥32 bytes)
- `ADMIN_PASSWORD` — default admin user password
- `ASPNETCORE_ENVIRONMENT` — set to `Development`

### Starting Services

1. **Start Docker daemon** (if not already running):
   ```
   dockerd &>/var/log/dockerd.log &
   ```

2. **Start SQL Server container**:
   ```
   docker start estok-sqlserver 2>/dev/null || \
   docker run -d --name estok-sqlserver \
     -e ACCEPT_EULA=Y -e "SA_PASSWORD=${SA_PASSWORD}" -e MSSQL_PID=Express \
     -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
   ```

3. **Start API** (use `--no-launch-profile` to avoid `launchSettings.json` overriding env vars):
   ```
   export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=EstokDemo;User Id=sa;Password=${SA_PASSWORD};TrustServerCertificate=True;"
   cd GLASTOKDEMO/EstokDemo.API && dotnet run --no-launch-profile --urls "http://0.0.0.0:5015"
   ```

4. **Start Blazor frontend**:
   ```
   cd GLASTOKDEMO/EstokDemo.Blazor && dotnet run --no-launch-profile --urls "http://0.0.0.0:5112"
   ```

### Gotchas

- **`launchSettings.json` overrides env vars**: The API's `launchSettings.json` sets `JWT_SECRET_KEY=REPLACE_ME_LOCAL_DEV` (20 chars, fails ≥32 byte check). Always use `--no-launch-profile` when running via `dotnet run`.
- **`appsettings.json` uses LocalDB**: The default connection string targets Windows LocalDB (`(localdb)\mssqllocaldb`). On Linux, override with `ConnectionStrings__DefaultConnection` env var pointing to Docker SQL Server.
- **Auto-migration on startup**: In Development mode, the API auto-applies EF Core migrations and seeds demo data (10 products, 3 categories, 3 warehouses).
- **Login rate limiting**: The `/api/auth/login` endpoint is rate-limited to 5 requests per 5 minutes per IP. Restart the API to clear the in-memory rate limit state if blocked.
- **Admin credentials**: Login with username `admin` and the value of `ADMIN_PASSWORD` env var. `ADMIN_PASSWORD` is applied on first start only (it replaces the migration-seeded admin hash; startup fails without it). Later restarts keep the current admin password; set `ADMIN_PASSWORD_RESET=true` once to reset it.

### Commands Reference
| Task | Command |
|------|---------|
| CI (GitHub) | Push/PR to `main` → [.github/workflows/dotnet-ci.yml](.github/workflows/dotnet-ci.yml) runs `restore`, `build Release`, `test` on `EstokDemo.sln` |
| CD (production) | CI yeşil → [.github/workflows/deploy-production.yml](.github/workflows/deploy-production.yml) SSH + `GLASTOKDEMO/scripts/deploy-prod.sh` (secrets: `PROD_SSH_*`, see `GLASTOKDEMO/DEPLOY.md`) |
| Build | `dotnet build EstokDemo.sln` |
| Test | `dotnet test EstokDemo.sln` (or `dotnet test GLASTOKDEMO/EstokDemo.Tests.Unit/EstokDemo.Tests.Unit.csproj`) |
| Swagger | `http://localhost:5015/swagger` |
| Blazor UI | `http://localhost:5112` |

### Production (Plesk — sunucucozumleri)

> Detay: [GLASTOKDEMO/DEPLOY.md](GLASTOKDEMO/DEPLOY.md) · [GLASTOKDEMO/PLESK-HANDOFF.md](GLASTOKDEMO/PLESK-HANDOFF.md)

**Taşıma (2026-08-31):** Hostinger VPS (`<OLD_VPS_IP>`) → Plesk `<PROD_SERVER_IP>`. Temiz kurulum + demo seed. Eski Hostinger IP dnsenable’da **silinmeli** (çift A → timeout).

| Bileşen | Adres |
|---------|--------|
| UI | `https://demo.glastok.com` → `127.0.0.1:8081` |
| API | `https://api.demo.glastok.com` → `127.0.0.1:8080` |
| SQL | Docker içi `estok-sqlserver` — **Azure SQL Edge** (Plesk’te MSSQL 2022 %100 CPU veriyordu) |
| Caddy | Kapalı (`docker-compose.plesk.yml`, profile `never`) |

**Sunucu:** `ssh root@<PROD_SERVER_IP>` · deploy path: `/opt/GlastokDemo/GLASTOKDEMO` · `.env` sunucuda (SA/JWT/ADMIN/TELEGRAM).

**Deploy:**
```bash
cd /opt/GlastokDemo/GLASTOKDEMO
bash scripts/deploy-plesk.sh
# veya: docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d --build
```

**DNS (dnsenable / İsimtescil NS):** A `demo` + A `api.demo` → `<PROD_SERVER_IP>`. Ana `glastok.com` ayrı IP (`<CDN_IP>`).

**GitHub CD secrets:** `PROD_SSH_HOST=<PROD_SERVER_IP>`, `PROD_SSH_USER=root`, `PROD_DEPLOY_PATH=/opt/GlastokDemo/GLASTOKDEMO`, `PROD_SSH_PRIVATE_KEY` (deploy key). Sunucuda git pull: `/root/.ssh/glastok_deploy`.

**Plesk panel:** `https://<PROD_SERVER_IP>:8443` · domain’ler ledajans.com webspace altında · vhost proxy: `demo.glastok.com`→8081, `api.demo.glastok.com`→8080.

**Sorun giderme:** `scripts/plesk-recover.sh`, `plesk-fix-sql-ram.sh`, `plesk-diag-sql.sh`, `plesk-letsencrypt.sh`.
