# EmployeeDemo.Api

A production-ready RESTful Web API built with **ASP.NET Core (.NET 10)** and **PostgreSQL (Supabase)** to manage employee records with strict validation, structured logging, health checks, rate limiting, OpenAPI + Scalar discovery, and production Docker deployment support for Render (while local development requires no Docker).

---

## Table of Contents

- [Project Overview & Features](#project-overview--features)
- [Technology Stack](#technology-stack)
- [Architecture & Folder Structure](#architecture--folder-structure)
- [Prerequisites](#prerequisites)
- [Local Development Setup](#local-development-setup)
- [Configuration & Environment Variables](#configuration--environment-variables)
- [Supabase PostgreSQL Integration](#supabase-postgresql-integration)
- [Database Migrations & Initialization](#database-migrations--initialization)
- [OpenAPI & Scalar Documentation](#openapi--scalar-documentation)
- [API Endpoints & Testing](#api-endpoints--testing)
- [Logging, Monitoring & Health Checks](#logging-monitoring--health-checks)
- [Build & Test Commands](#build--test-commands)
- [Render Deployment (Docker)](#render-deployment-docker)
- [Vercel Angular Frontend Integration & CORS](#vercel-angular-frontend-integration--cors)
- [Troubleshooting](#troubleshooting)
- [Security & Git Guidelines](#security--git-guidelines)

---

## Project Overview & Features

- **Backward-Compatible REST API**: Full CRUD lifecycle on `/api/employees` preserving the JSON array contract (`EmployeeResponse[]`) and JSON fields (`id`, `name`, `email`, `department`), plus `/api/employees/paged` for envelope-based pagination.
- **Filtering, Sorting & Pagination**: Server-side search (`search`), exact department filtering (`department`), sorting (`sortBy`, `sortDirection`), and bounded pagination (`page`, `pageSize`, max `100`) with `X-Total-Count`, `X-Page`, `X-Page-Size`, and `X-Total-Pages` response headers.
- **Validation & Conflict Protection**: Request DTOs (`CreateEmployeeRequest`, `UpdateEmployeeRequest`) with DataAnnotations, whitespace checks, email uniqueness enforcement (`409 Conflict`), and route parameter bounds validation.
- **RFC 9457 ProblemDetails Error Handling**: Global `IExceptionHandler` (`GlobalExceptionHandler`) and `UseStatusCodePages()` map errors consistently while suppressing stack traces and connection strings in Staging/Production.
- **OpenAPI 3.1 + Scalar UI**: Native `Microsoft.AspNetCore.OpenApi` document generation paired with `Scalar.AspNetCore` interactive UI in Development, restricted by default in Production.
- **Supabase PostgreSQL Resilience**: Automatic support for key-value and `postgres://` / `postgresql://` connection strings, enforced TLS (`SSL Mode=Require`), connection pooling, transient retry execution strategy, and Supavisor port `6543` compatibility.
- **Production Security & Operations**: Serilog structured logging, defensive security headers, IP-partitioned fixed-window rate limiting (`429 Too Many Requests`), request timeouts (30s), forwarded proxy headers (`X-Forwarded-For`, `X-Forwarded-Proto`), graceful shutdown (20s), and liveness/readiness health endpoints.

---

## Technology Stack

| Component | Technology / Package |
|---|---|
| Framework | ASP.NET Core Web API (`net10.0`, .NET 10) |
| ORM & Database | Entity Framework Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.3` (Supabase PostgreSQL) |
| API Discovery | `Microsoft.AspNetCore.OpenApi` `10.0.12` + `Scalar.AspNetCore` `2.14.9` |
| Logging | `Serilog.AspNetCore` `11.0.1` (Console in all envs, rolling file in Development) |
| Testing | xUnit `2.9.*`, `Microsoft.AspNetCore.Mvc.Testing` `10.*`, `Microsoft.EntityFrameworkCore.Sqlite` `10.*` |
| Hosting Target | Render Web Service (Docker container via `Dockerfile`; local dev requires no Docker) |
| Frontend Target | Angular SPA hosted on Vercel |

---

## Architecture & Folder Structure

```text
EmployeeDemo.Api/
├── Controllers/
│   └── EmployeesController.cs          # REST endpoints, validation attributes, OpenAPI metadata
├── Data/
│   ├── Configurations/
│   │   └── EmployeeConfiguration.cs    # EF Core table, max lengths, and query indexes
│   └── EmployeeDbContext.cs            # DbContext loading assembly entity configurations
├── DTOs/
│   └── EmployeeDtos.cs                 # Request, response, query, and pagination contracts
├── Exceptions/
│   └── AppException.cs                 # Domain exceptions (NotFound, Conflict, BadRequest)
├── Health/
│   └── DatabaseHealthCheck.cs          # Bounded-timeout DB check & JSON health writer
├── Middleware/
│   ├── GlobalExceptionHandler.cs       # Global RFC 9457 ProblemDetails handler
│   └── SecurityHeadersMiddleware.cs    # Defensive security headers (CSP, X-Frame-Options, etc.)
├── Migrations/
│   ├── 20260923074559_InitialCreate.cs
│   ├── 20261208093500_AddEmployeeConstraintsAndIndexes.cs
│   └── EmployeeDbContextModelSnapshot.cs
├── Models/
│   └── Employee.cs                     # Employee entity
├── Options/
│   └── AppOptions.cs                   # Strongly-typed validated options (Database, Cors, OpenApi, RateLimiting)
├── Properties/
│   └── launchSettings.json             # Local HTTP (:5216) and HTTPS (:7250) profiles
├── Services/
│   ├── IEmployeeService.cs
│   └── EmployeeService.cs              # Async CRUD, AsNoTracking reads, filtering, sorting, pagination
├── Utilities/
│   ├── ConnectionStringHelper.cs       # Npgsql / URI parser, SSL & pooler normalizer, secret-safe metadata
│   └── StartupSummaryLogger.cs         # Local console startup banner & DB probe
├── tests/
│   └── EmployeeDemo.Api.Tests/         # Unit & WebApplicationFactory integration tests
├── .dockerignore                       # Excludes bin, obj, logs, tests, .env, and local secret files from Docker image
├── .env.example                        # Safe environment variable template
├── .gitattributes                      # Line-ending rules (LF enforced for *.sh scripts)
├── .gitignore                          # Excludes bin, obj, logs, .vs, .env, keys, publish output
├── appsettings.json                    # Base non-secret configuration defaults
├── appsettings.Development.json        # Development logging, local Angular CORS, OpenAPI enabled
├── appsettings.Staging.json            # Staging defaults
├── appsettings.Production.json         # Production defaults (OpenAPI disabled, strict logging)
├── appsettings.example.json            # Safe appsettings template
├── Dockerfile                          # Multi-stage .NET 10 SDK/ASP.NET production image for Render
├── EmployeeDemo.Api.csproj
├── EmployeeDemo.Api.http               # VS / REST Client requests
├── EmployeeDemo.Api.sln
├── Program.cs                          # Host, Serilog, DI, middleware pipeline, PORT binding
├── README.md
└── render-build.sh                     # Legacy non-Docker Render build script (kept for reference)
```

---

## Prerequisites

- **.NET 10 SDK** (or newer SDK such as .NET 11 SDK targeting `net10.0`)
- **Supabase PostgreSQL instance** (or local PostgreSQL 15+ for offline local work)
- **Git**

Verify your installed SDK:

```bash
dotnet --info
```

---

## Local Development Setup

### 1. Clone and Restore

```bash
git clone https://github.com/surindersaini2050/EmployeeDemo.Api.git
cd EmployeeDemo.Api
dotnet restore EmployeeDemo.Api.sln
```

### 2. Configure Your Database Connection Safely

Do **not** place credentials in `appsettings.json` or `appsettings.Development.json`. Configure your connection string using any of these gitignored local options (loaded automatically in priority order):

1. **`.NET User Secrets`** (stored outside the repository):

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=aws-0-YOUR-REGION.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.YOUR_PROJECT_REF;Password=YOUR_SUPABASE_DB_PASSWORD;SSL Mode=Require"
```

2. **Gitignored `.env` file** (automatically loaded in `Development`):

```powershell
Copy-Item .env.example .env
# Then edit .env with your real Supabase ConnectionStrings__DefaultConnection
```

3. **Gitignored `appsettings.Local.json`** (automatically loaded locally, excluded from publish):

```powershell
Copy-Item appsettings.example.json appsettings.Local.json
# Then edit appsettings.Local.json with your real DefaultConnection
```

Alternatively, export `ConnectionStrings__DefaultConnection` as a shell environment variable before running:

```powershell
# PowerShell
$env:ConnectionStrings__DefaultConnection="Host=aws-0-YOUR-REGION.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.YOUR_PROJECT_REF;Password=YOUR_SUPABASE_DB_PASSWORD;SSL Mode=Require"
```

### 3. Run the Application Locally

```bash
dotnet run --launch-profile http
```

Or with HTTPS enabled:

```bash
dotnet run --launch-profile https
```

When running in `Development`, the console prints a startup diagnostic banner automatically:

```text
============================================================
  Application : EmployeeDemo.Api v1.0.0
  Environment : Development
  App URL(s)  : http://localhost:5216
  OpenAPI JSON: http://localhost:5216/openapi/v1.json
  Scalar UI   : http://localhost:5216/scalar
  Database    : Connected (PostgreSQL)
  Status      : Started (Healthy)
============================================================
```

If no database connection string is configured yet, the app still starts gracefully in degraded mode so you can inspect OpenAPI/Scalar and `/health/live`.

---

## Configuration & Environment Variables

All configuration options are strongly typed in `Options/AppOptions.cs` and validated on startup.

| Key (JSON / Env Var) | Default | Description |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` (runtime) / `Development` (`launchSettings.json`) | Active hosting environment (`Development`, `Staging`, `Production`) |
| `PORT` | `10000` (Docker) / *(Render-assigned)* | Port bound on `0.0.0.0` automatically when `ASPNETCORE_URLS` is not set |
| `ConnectionStrings__DefaultConnection` | `""` | Primary PostgreSQL connection string (key-value format) |
| `DATABASE_URL` | `""` | Fallback `postgres://` or `postgresql://` connection URI |
| `Database__MaxPoolSize` | `15` | Maximum Npgsql connection pool size (`1`–`100`) |
| `Database__MinPoolSize` | `0` | Minimum idle pool connections (`0`–`50`) |
| `Database__ConnectionTimeoutSeconds` | `15` | Connection open timeout in seconds |
| `Database__CommandTimeoutSeconds` | `30` | EF Core / SQL command timeout in seconds |
| `Database__MaxRetryCount` | `3` | EF Core transient failure retry count |
| `Database__MaxRetryDelaySeconds` | `5` | Maximum backoff delay between retries |
| `Database__ApplyMigrationsOnStartup` | `false` | Opt-in automatic EF Core migrations on startup (keep `false` in Production) |
| `Database__CheckConnectionOnStartup` | `true` | Probes DB connectivity asynchronously after server start |
| `Cors__AllowedOriginsCsv` | `""` | Comma/semicolon-separated origins (ideal for Render env vars) |
| `ALLOWED_ORIGINS` | `""` | Alternative comma-separated origins env var |
| `Cors__AllowCredentials` | `false` | Enable `Access-Control-Allow-Credentials` (only when explicit origins are configured) |
| `OpenApi__Enabled` | `false` (`true` in Dev) | Enables `/openapi/v1.json` and `/scalar` outside Development |
| `OpenApi__AccessKey` | `""` | Required `X-Docs-Key` header value when `OpenApi__Enabled=true` in Production |
| `RateLimiting__Enabled` | `true` | Enables global IP-partitioned fixed-window rate limiter |
| `RateLimiting__PermitLimit` | `100` | Max requests per IP per window |
| `RateLimiting__WindowSeconds` | `60` | Fixed window duration in seconds |
| `RateLimiting__QueueLimit` | `0` | Queued requests before rejecting with `429` |

---

## Supabase PostgreSQL Integration

`Utilities/ConnectionStringHelper.cs` parses both Npgsql key-value connection strings and `postgres://` / `postgresql://` URIs safely:

1. **IPv4 Pooler Required on Render**: Render Free Tier outbound networking is IPv4-only, whereas Supabase direct connections (`db.<project>.supabase.co:5432`) default to IPv6. Always use your **Supabase Pooler host** (`aws-0-<region>.pooler.supabase.com`).
2. **Session Pooler (`Port=5432`) vs Transaction Pooler (`Port=6543`)**:
   - **Port `5432` (Session Pooler)**: IPv4-compatible, supports prepared statements and EF Core migrations (`dotnet ef database update`).
   - **Port `6543` (Transaction Pooler / Supavisor)**: IPv4-compatible and ideal for high-concurrency short-lived queries. When port `6543` (or `?pgbouncer=true`) is detected, `ConnectionStringHelper` automatically applies `MaxAutoPrepare=0` and `NoResetOnClose=true` so Npgsql works reliably with Supavisor transaction pooling.
3. **SSL Enforcement**: Non-local hosts automatically default to `SSL Mode=Require` and reject `SSL Mode=Disable` with an `InvalidOperationException`.
4. **Zero Credential Exposure**: Passwords and usernames are never logged in Serilog output, health responses, or startup summaries.

---

## Database Migrations & Initialization

Existing migrations in `Migrations/`:
- `20260923074559_InitialCreate`: Creates `"Employees"` table (`Id`, `Name`, `Email`, `Department`).
- `20261208093500_AddEmployeeConstraintsAndIndexes`: Applies column max lengths (`Name`: 100, `Email`: 254, `Department`: 100) and indexes (`IX_Employees_Email`, `IX_Employees_Department`, `IX_Employees_Name`).

Apply pending migrations using EF Core CLI against your **Session Pooler (port `5432`)** connection string (do not run DDL migrations through transaction pooler port `6543`):

```bash
dotnet tool install --global dotnet-ef
dotnet ef database update --connection "Host=aws-0-YOUR-REGION.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.YOUR_PROJECT_REF;Password=YOUR_SUPABASE_DB_PASSWORD;SSL Mode=Require"
```

---

## OpenAPI & Scalar Documentation

- **Local Development URLs** (with `http` launch profile):
  - **OpenAPI 3.1 JSON**: `http://localhost:5216/openapi/v1.json`
  - **Scalar Interactive UI**: `http://localhost:5216/scalar`
- **Local Development URLs** (with `https` launch profile):
  - **OpenAPI 3.1 JSON**: `https://localhost:7250/openapi/v1.json`
  - **Scalar Interactive UI**: `https://localhost:7250/scalar`

### Production Access Restrictions

- In `Production` and `Staging`, `/openapi/v1.json` and `/scalar` are **disabled by default** (`OpenApi:Enabled = false`, returning `404`).
- In `Production`, even if `OpenApi__Enabled=true` is set, endpoints remain disabled unless `OpenApi__AccessKey` is also set. Requests to `/openapi/*` and `/scalar/*` must then include the matching `X-Docs-Key` header (verified via constant-time comparison), returning `403 Forbidden` otherwise.
- Note: Endpoints do not currently enforce JWT authentication so existing Angular integrations remain compatible. If a `"Bearer"` authentication scheme is registered in DI later, the OpenAPI document transformer automatically documents the `Bearer` JWT security scheme.

---

## API Endpoints & Testing

| Method | Route | Description | Status Codes |
|---|---|---|---|
| `GET` | `/api/employees` | List employees as JSON array (`search`, `department`, `sortBy`, `sortDirection`, `page`, `pageSize` + pagination headers) | `200`, `400`, `429`, `503` |
| `GET` | `/api/employees/paged` | List employees wrapped in `PagedResponse<EmployeeResponse>` | `200`, `400`, `429`, `503` |
| `GET` | `/api/employees/{id}` | Get single employee by positive integer `id` | `200`, `400`, `404`, `429`, `503` |
| `POST` | `/api/employees` | Create a new employee (`name`, `email`, `department`) | `201`, `400`, `409`, `429`, `503` |
| `PUT` | `/api/employees/{id}` | Update existing employee | `200`, `400`, `404`, `409`, `429`, `503` |
| `DELETE` | `/api/employees/{id}` | Delete employee and return deleted record | `200`, `400`, `404`, `429`, `503` |
| `GET` | `/health` | Combined liveness + database readiness JSON check | `200`, `503` |
| `GET` | `/health/live` | Process liveness probe (no DB call) | `200` |
| `GET` | `/health/ready` | Database readiness probe (`SELECT 1` with 5s timeout) | `200`, `503` |

### Sample `curl` Requests

```bash
# List employees with filtering, sorting, and pagination headers
curl -i "http://localhost:5216/api/employees?department=Engineering&sortBy=name&sortDirection=asc&page=1&pageSize=20"

# Create employee
curl -i -X POST "http://localhost:5216/api/employees" \
  -H "Content-Type: application/json" \
  -d '{"name":"Jane Doe","email":"jane.doe@example.com","department":"Engineering"}'

# Health check
curl -i "http://localhost:5216/health"
```

You can also execute requests directly from `EmployeeDemo.Api.http` in Visual Studio or VS Code REST Client.

---

## Logging, Monitoring & Health Checks

- **Serilog Structured Logging**: Configured in `Program.cs` with `FromLogContext`, application/environment enrichment, `Console` output in all environments (captured automatically by Render), and rolling daily files (`logs/employeedemo-dev-.log`, 7-day retention) in `Development` only.
- **Health Endpoints** (exempt from rate limiting, request logging downgraded to `Verbose`):
  - `/health/live`: Fast process health check (`200 OK`).
  - `/health/ready`: Verifies PostgreSQL connectivity with a 5-second timeout (`200 OK` or `503 Service Unavailable`).
  - `/health`: Combined readiness check returning structured JSON with check durations and sanitized descriptions.
- **Global Error Handling**: Unhandled exceptions are converted into RFC 9457 `ProblemDetails` with `traceId`. Stack traces and database error specifics are never returned in non-Development responses.

---

## Build & Test Commands

```bash
# Restore dependencies
dotnet restore EmployeeDemo.Api.sln

# Build full solution in Release mode
dotnet build EmployeeDemo.Api.sln -c Release --no-restore

# Run all unit and integration tests in Release mode
dotnet test EmployeeDemo.Api.sln -c Release --no-restore

# Publish framework-dependent Release artifacts (matches Dockerfile publish step)
dotnet publish EmployeeDemo.Api.csproj -c Release -o ./publish --no-restore /p:UseAppHost=false
```

---

## Render Deployment (Docker)

Docker is configured **only for production hosting on Render** via the root [`Dockerfile`](Dockerfile) and [`.dockerignore`](.dockerignore). Local development continues to run directly with the .NET SDK (`dotnet run --launch-profile http`) and does **not** require Docker.

### How the Production Container Works

- **Multi-Stage Build**:
  - Stage 1 (`mcr.microsoft.com/dotnet/sdk:10.0`) restores `EmployeeDemo.Api.csproj` in an isolated cache layer and publishes `Release` artifacts (`--no-restore /p:UseAppHost=false`).
  - Stage 2 (`mcr.microsoft.com/dotnet/aspnet:10.0`) runs `dotnet EmployeeDemo.Api.dll` under the built-in non-root `$APP_UID` user with native ICU globalization and TLS CA certificates installed.
- **Port & Proxy Binding**:
  - The container sets `ASPNETCORE_ENVIRONMENT=Production`, clears `ASPNETCORE_HTTP_PORTS`, sets default `PORT=10000`, and exposes `10000`.
  - `Program.cs` reads Render's `PORT` environment variable at runtime and binds Kestrel to `http://0.0.0.0:$PORT` (defaulting to `10000` inside containers).
  - Render terminates HTTPS at its reverse proxy and forwards HTTP to the container with `X-Forwarded-Proto: https` and `X-Forwarded-For`. `Program.cs` enables `UseForwardedHeaders()` (`KnownIPNetworks` and `KnownProxies` cleared, `ForwardLimit = 2`) and intentionally skips Kestrel `UseHttpsRedirection()` when no HTTPS port is bound in the container, preventing redirect loops while preserving `https` scheme detection and real client IP rate limiting.
- **Secret Isolation**:
  - `.dockerignore` excludes `.env`, `.env.*`, `appsettings.Local.json`, `appsettings.*.local.json`, `appsettings.example.json`, `tests/`, `logs/`, `bin/`, `obj/`, and `.vs/` from the Docker build context. All production secrets must be supplied via Render Environment Variables.

### Step-by-Step Deployment Instructions

1. **Push Code to GitHub**:
   Ensure `Dockerfile`, `.dockerignore`, and `Program.cs` are committed and verify `appsettings.json` and `appsettings.Development.json` contain no secrets, then push to `https://github.com/surindersaini2050/EmployeeDemo.Api`.
2. **Create Web Service on Render**:
   - Sign in to [Render](https://render.com) -> **New +** -> **Web Service**.
   - Connect your GitHub repository (`EmployeeDemo.Api`).
3. **Configure Service Settings**:
   - **Language / Runtime**: **`Docker`** (Render automatically detects `./Dockerfile` at the repository root).
   - **Branch**: `main`
   - **Region**: Select a region close to your Supabase project (e.g., Singapore / Frankfurt / Oregon) to minimize database latency.
   - **Root Directory**: *(leave blank)*
   - **Dockerfile Path**: `./Dockerfile` *(default)*
   - **Docker Build Context Directory**: `.` *(default)*
   - **Docker Command**: *(leave blank — uses `ENTRYPOINT ["dotnet", "EmployeeDemo.Api.dll"]` from `Dockerfile`)*
   - **Instance Type**: `Free` (or paid tier for always-on availability)
   - **Health Check Path**: `/health/live` (recommended for Free Tier deploys so transient Supabase sleep/cold starts don't fail container boot; use `/health` or `/health/ready` if you want deploys gated on active DB connectivity).
4. **Configure Render Environment Variables**:
   Add these under **Environment -> Environment Variables** in the Render Dashboard:

   | Key | Value |
   |---|---|
   | `ASPNETCORE_ENVIRONMENT` | `Production` *(also defaulted in `Dockerfile`)* |
   | `ConnectionStrings__DefaultConnection` | `Host=aws-0-<region>.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.<project-ref>;Password=<your-password>;SSL Mode=Require` |
   | `Cors__AllowedOriginsCsv` | `https://your-angular-app.vercel.app` |
   | `OpenApi__Enabled` | `false` |
   | `RateLimiting__Enabled` | `true` |
   | `RateLimiting__PermitLimit` | `100` |
   | `RateLimiting__WindowSeconds` | `60` |
   | `Database__ApplyMigrationsOnStartup` | `false` |

   > **Notes:**
   > - You may pass `DATABASE_URL` (`postgresql://...`) instead of `ConnectionStrings__DefaultConnection` — `ConnectionStringHelper` supports both and enforces `SSL Mode=Require`.
   > - Render injects `PORT` automatically (default `10000`). Do **not** hardcode `ASPNETCORE_URLS` on Render unless you intentionally want to override `PORT`.

5. **Deploy & Verify**:
   Once live at `https://<your-service>.onrender.com`, verify:
   - `GET https://<your-service>.onrender.com/health/live` -> `200 OK`
   - `GET https://<your-service>.onrender.com/health` -> `200 OK` (`Healthy`)
   - `GET https://<your-service>.onrender.com/api/employees` -> `200 OK`

### Optional: Test the Production Container Locally

You do **not** need Docker for local development, but if you have Docker installed and want to test the production image locally before deploying to Render:

```bash
# Build the production image
docker build -t employeedemo-api:prod .

# Run in Production mode on port 10000 with your Supabase Pooler connection string
docker run --rm -p 10000:10000 \
  -e ConnectionStrings__DefaultConnection="Host=aws-0-YOUR-REGION.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.YOUR_PROJECT_REF;Password=YOUR_SUPABASE_DB_PASSWORD;SSL Mode=Require" \
  -e Cors__AllowedOriginsCsv="https://your-angular-app.vercel.app" \
  employeedemo-api:prod
```

Verify the running container:

```bash
curl -i http://localhost:10000/health/live
curl -i -H "X-Forwarded-Proto: https" -H "X-Forwarded-For: 203.0.113.10" http://localhost:10000/health
```

### Render Deployment & Free-Tier Considerations

- **Cold Starts & Spin-Down**: Render Free Tier Web Services spin down after ~15 minutes of inactivity. The next incoming request incurs a cold start (container wake-up + Supabase pooler handshake).
- **Docker Layer Caching**: Because `Dockerfile` restores `EmployeeDemo.Api.csproj` before copying source files, unchanged NuGet packages are cached across Render Docker builds.
- **No Persistent Disk**: Ephemeral container disk resets on redeploy; file logging is disabled outside `Development` (`Console` logs stream directly to Render Logs).
- **Supabase Free Tier**: Direct DB connections (`db.*.supabase.co`) may be IPv6-only; Render Free Tier outbound networking is IPv4-only, so always use the IPv4 Supabase Pooler host (`*.pooler.supabase.com`). Apply EF Core migrations from your local machine or CI against Session Pooler port `5432`, not inside container startup.
- **Legacy Non-Docker Script**: [`render-build.sh`](render-build.sh) remains in the repository for reference if non-Docker Linux deployment is ever needed, but Docker is the recommended production path for .NET 10 on Render.

---

## Vercel Angular Frontend Integration & CORS

1. Set `Cors__AllowedOriginsCsv` (or `ALLOWED_ORIGINS`) in Render to your exact Vercel domain(s), e.g.:
   ```text
   https://employee-demo.vercel.app,https://custom-domain.com
   ```
   > **Security warning**: Avoid wildcard `*.vercel.app` origins in Production so untrusted third-party Vercel apps cannot call your API via browsers.
2. In your Angular `environment.prod.ts`, point `apiBaseUrl` to your Render HTTPS URL (`https://<your-service>.onrender.com`).
3. Exposed CORS headers include `X-Total-Count`, `X-Page`, `X-Page-Size`, `X-Total-Pages`, and `Location`, so Angular `HttpClient` (`{ observe: 'response' }`) can read pagination counts directly from `GET /api/employees`.

---

## Troubleshooting

| Symptom | Cause & Fix |
|---|---|
| `Network is unreachable` connecting to Supabase from Render | Direct Supabase host (`db.*.supabase.co`) resolved to IPv6 on Render's IPv4 network. Switch to `aws-0-<region>.pooler.supabase.com`. |
| Prepared statement errors on Supabase port `6543` | Transaction pooler mode does not persist prepared statements. `ConnectionStringHelper` automatically sets `MaxAutoPrepare=0` and `NoResetOnClose=true` when `Port=6543`. |
| `Failed to find a valid ICU package` on Linux | Only occurs on minimal non-Docker Linux images missing `libicu`; `mcr.microsoft.com/dotnet/aspnet:10.0` includes ICU natively (for minimal custom images, set `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`). |
| `CORS policy blocked` in browser from Vercel | Ensure `Cors__AllowedOriginsCsv` matches the exact `https://...` origin (no trailing slash). |
| `/openapi/v1.json` or `/scalar` returns `404` in Production | Documentation is intentionally disabled in Production unless `OpenApi__Enabled=true` AND `OpenApi__AccessKey` is set and sent via `X-Docs-Key`. |
| `MSB3027: Could not copy ... EmployeeDemo.Api.exe` on Windows | A local instance of `EmployeeDemo.Api.exe` is still running; stop the running IDE/terminal process before rebuilding Debug. |

---

## Security & Git Guidelines

- **Never commit or bake secrets**: `.env`, `.env.*`, `appsettings.Local.json`, certificates, and keys are excluded in both `.gitignore` and `.dockerignore` (`.dockerignore` also excludes `appsettings.example.json` and `tests/`).
- **Credential Rotation Reminder**: Initial repository commit `2726b5b` contained database credentials in `appsettings.json` / `appsettings.Development.json` and IDE cache files in `.vs/`. Although credentials have been removed from the working tree, rotate your Supabase database password in the Supabase Dashboard immediately and keep secrets strictly in User Secrets / environment variables.
- **No Sensitive Logs**: Connection strings, passwords, and raw stack traces are excluded from Production responses and diagnostic logs.
