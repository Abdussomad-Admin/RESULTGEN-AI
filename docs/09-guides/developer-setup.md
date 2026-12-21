# Developer Setup Guide

**Status:** Written 21 December 2026 (Day 1). Describes the setup actually used on the development PC
(Windows 11, 8 GB RAM). Docker is deliberately not used: it needs too much memory on this machine.

## 1. Prerequisites

| Tool | Version used | Check with |
|---|---|---|
| .NET SDK | 10.0.404 (pinned by `global.json`, later 10.0.4xx patches also accepted) | `dotnet --version` |
| Node.js | 24.13.0 | `node --version` |
| npm | 11.6.2 | `npm --version` |
| PostgreSQL | 18 (installed with winget, see below) | `psql --version` |
| Git | any recent version, with Git Credential Manager for pushing | `git --version` |

## 2. PostgreSQL (native install, no Docker)

```powershell
winget install --id PostgreSQL.PostgreSQL.18 --interactive
```

In the installer: choose your own password for the `postgres` superuser (keep it in a password
manager, never in the repo), keep port **5432**, and skip Stack Builder.

Check it is running:

```powershell
Get-Service postgresql*
& "C:\Program Files\PostgreSQL\18\bin\psql.exe" --version
```

If `psql` is not found by name, the installer did not add it to PATH; use the full path above, or add
`C:\Program Files\PostgreSQL\18\bin` to your user PATH.

Create the development database (you will be asked for the `postgres` password):

```powershell
& "C:\Program Files\PostgreSQL\18\bin\createdb.exe" -U postgres resultgen_dev
```

## 3. Connection string in user-secrets (never in appsettings)

ASP.NET Core **user-secrets** stores development settings in your Windows profile
(`%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`), outside the repo, so a password can never be
committed by accident. Run these yourself, replacing `<your password>`:

```powershell
dotnet user-secrets init --project src/ResultGen.Api
```

```powershell
dotnet user-secrets set "ConnectionStrings:ResultGen" "Host=localhost;Port=5432;Database=resultgen_dev;Username=postgres;Password=<your password>" --project src/ResultGen.Api
```

The API does not read the database yet (no `DbContext` until the data model is designed), so this is
preparation for Day 2.

## 4. Run the API

```powershell
dotnet run --project src/ResultGen.Api --launch-profile http
```

- Health check: http://localhost:5033/api/health returns `{"status":"ok"}`
- API explorer (Development only): http://localhost:5033/scalar
- OpenAPI document: http://localhost:5033/openapi/v1.json

## 5. Run the web app

In a second terminal:

```powershell
cd web
npm install
npm run dev
```

Open http://localhost:5173. The page shows "ResultGen AI" and "API health: ok" when the API is running.
Vite forwards every `/api/...` request to http://localhost:5033 (see `web/vite.config.ts`).

## 6. Run the tests

```powershell
dotnet test
```

Day 1 result: 1 integration test passed (`GET /api/health` returns 200 and `status: ok`). The unit test
project is intentionally empty until the results calculation code lands on Day 3.

Build the frontend for production (type-check + bundle):

```powershell
cd web
npm run build
```

## 7. Repository layout

```
ResultGen.slnx                 Solution (new XML solution format used by .NET 10)
global.json                    Pins the .NET SDK
Directory.Build.props          Shared C# settings for every project
src/ResultGen.Api              ASP.NET Core Web API (controllers, startup)
src/ResultGen.Core             Domain logic, no infrastructure dependencies
src/ResultGen.Infrastructure   Database (EF Core + Npgsql) and external services
tests/ResultGen.UnitTests      Tests for Core
tests/ResultGen.IntegrationTests  In-memory HTTP tests of the API
web/                           React + Vite + TypeScript frontend
docs/                          Documentation
```

Package versions (Day 1): Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4,
Microsoft.EntityFrameworkCore.Design 10.0.16, Microsoft.AspNetCore.OpenApi 10.0.15,
Scalar.AspNetCore 3.6.0, Microsoft.AspNetCore.Mvc.Testing 10.0.16, xunit 2.9.3. Frontend from
create-vite 9.4.1: React 19, Vite 8, TypeScript 7.
