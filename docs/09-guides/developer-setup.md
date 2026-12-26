# Developer Setup Guide

**Status:** Updated 21 December 2026 (Day 2: database, sign-in, seed data). Describes the setup actually used on the development PC
(Windows 11, 8 GB RAM). Docker is deliberately not used: it needs too much memory on this machine.

## 1. Prerequisites

| Tool | Version used | Check with |
|---|---|---|
| .NET SDK | 10.0.404 (pinned by `global.json`, later 10.0.4xx patches also accepted) | `dotnet --version` |
| Node.js | 24.13.0 | `node --version` |
| npm | 11.6.2 | `npm --version` |
| PostgreSQL | 18.7 (installed with winget, see below) | `psql --version` |
| dotnet-ef | 10.0.16, as a **local tool** (`dotnet-tools.json`) | `dotnet ef --version` |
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

You do not need to create the database by hand: EF Core migrations create `resultgen_dev` when the API
starts in Development (section 4), and the tests create their own `resultgen_test`.

DBeaver (or pgAdmin) connects with host `localhost`, port `5432`, user `postgres` and your password.

## 3. Secrets in user-secrets (never in appsettings or the repo)

ASP.NET Core **user-secrets** stores development settings in your Windows profile
(`%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`), outside the repo, so a password can never be
committed by accident. The project is already initialised (its `UserSecretsId` is in
`src/ResultGen.Api/ResultGen.Api.csproj`). Run this yourself, replacing `<your password>`:

```powershell
dotnet user-secrets set "ConnectionStrings:ResultGen" "Host=localhost;Port=5432;Database=resultgen_dev;Username=postgres;Password=<your password>" --project src/ResultGen.Api
```

**Demo seed password.** The fictional demo accounts share one password stored as `Seed:DemoPassword`.
A random one was generated on Day 2. To see it, or set your own (at least 10 characters with upper and
lower case, a digit and a symbol):

```powershell
dotnet user-secrets list --project src/ResultGen.Api
```

```powershell
dotnet user-secrets set "Seed:DemoPassword" "<a demo password>" --project src/ResultGen.Api
```

If it is missing, the seed still creates schools and students but no user accounts, and logs a warning.

Check what is set without printing secret values:

```powershell
dotnet user-secrets list --project src/ResultGen.Api | ForEach-Object { ($_ -split ' = ')[0] }
```

## Quick start: one command

Double-click **`start-dev.cmd`** in the repository folder (`stop-dev.cmd` stops it). Or, from the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File .\start-dev.ps1
```

`start-dev.ps1` first stops any ResultGen API or web server already listening on ports 5033 and 5173
(from an earlier run, `dotnet run` or Visual Studio); it never touches other programs. Then it opens two
PowerShell windows, **ResultGen API** (http://localhost:5033) and **ResultGen Web** (http://localhost:5173),
waits until `/api/health` answers, prints the URLs and demo accounts, and opens the app in your browser.

To stop everything:

```powershell
powershell -ExecutionPolicy Bypass -File .\stop-dev.ps1
```

### The app does not open?
- **"Running scripts is disabled on this system".** Windows blocks `.ps1` files by default, including `npm` itself, so
  `npm run dev` and `.\start-dev.ps1` fail in a normal PowerShell window. Use `start-dev.cmd`, or type `npm.cmd`.
- **Only the API is running.** `dotnet run` starts only half the app. The web app must run too.
- **Another project opens instead.** It is using port 5173. `start-dev.cmd` then picks the next free port and prints it.

### One way at a time
Run the API from **one** place: `start-dev.ps1`, **or** F5 in Visual Studio (profile `http`) plus
`npm run dev` in `web`, **or** the manual steps below. A running API keeps `ResultGen.Core.dll` and
`ResultGen.Infrastructure.dll` in `src\ResultGen.Api\bin\Debug` open, so building again from another place fails
with **MSB3027 / MSB3021** "file is being used by another process" errors and **MSB3026** retry warnings
(4 errors and 20 warnings). Nothing is wrong with the code: run `stop-dev.ps1` (or close the "ResultGen API"
window, or stop debugging) and build again.

**Sign-in shows "Can't reach the ResultGen server"?** Then the browser got no answer from the API: it is not
running. Run `start-dev.ps1` again. In Development the API does not redirect http to https. If it did, the
browser would follow the redirect to https://localhost:7018, a different origin, and the request would fail.

## 4. Run the API

```powershell
dotnet run --project src/ResultGen.Api --launch-profile http
```

In Development, startup applies any pending EF Core migrations to `resultgen_dev` and runs the
**idempotent demo seed** (it skips schools that already exist):

| School | Accounts (all use `Seed:DemoPassword`) | Data |
|---|---|---|
| Greenfield College | `admin@greenfield.demo`, `teacher1@greenfield.demo`, `teacher2@greenfield.demo`, `parent1@greenfield.demo`, `parent2@greenfield.demo`, `student1@greenfield.demo`, `student2@greenfield.demo` | 2026/2027 with 3 terms (First current), JSS 2A and JSS 2B, 5 subjects, 40 students |
| Riverside Academy | same pattern with `@riverside.demo` | same shape, different students |

Teacher 1 teaches Mathematics and Basic Science in both classes; teacher 2 teaches English, Social
Studies and Civic Education in JSS 2A only. Parent 1 has two children, parent 2 one. Everything is fictional.

To try the platform owner pages (create a school, invite its admin), set your own owner account. Do not reuse the demo password:

```powershell
dotnet user-secrets set "PlatformOwner:Email" "<your email>" --project src/ResultGen.Api
```

```powershell
dotnet user-secrets set "PlatformOwner:Password" "<a new password>" --project src/ResultGen.Api
```

The account is created the next time the API starts.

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

Open http://localhost:5173 and sign in with a demo account. Vite forwards every `/api/...` request to
http://localhost:5033 (see `web/vite.config.ts`). To point it at an API on another address, set the
`RESULTGEN_API_URL` environment variable before `npm run dev`. The auth cookie is `Secure`; Chrome, Edge and Firefox
accept it on `http://localhost`, Safari does not.

## 6. Run the tests

```powershell
dotnet test
```

- **Unit tests** (`tests/ResultGen.UnitTests`): permission map, tenant write guard, validators, the result
  calculator (grades, averages, ranking), grading rules and CSV parsing. No database.
- **Integration tests** (`tests/ResultGen.IntegrationTests`): run the real API in memory. The PostgreSQL
  tests read your `ConnectionStrings:ResultGen` from user-secrets, switch the database name to
  **`resultgen_test`**, then drop, migrate and seed that database at the start of each run. They never
  touch `resultgen_dev`. Without a connection string they are reported as **skipped** with the reason.

The latest results are recorded in the Day 2 plan's status and in the commit history.

## 6a. Day 3 demo data and features
- On first start after pulling Day 3, the API applies migration `AssessmentsAndResults` and the seeder adds,
  for each demo school: CA (40) and Exam (60) components, the default grading key, 4 topics per subject and
  a first-term CA and Exam per class and subject with fictional scores. It skips a school that already has them.
- New packages, restored automatically: `CsvHelper` (Core), `QuestPDF` (Infrastructure, Community licence,
  see ADR-0006) and `@mui/x-data-grid` (web).
- Try it: as `admin@greenfield.demo` open **Results** and publish a class, then click a PDF icon; as
  `teacher1@greenfield.demo` open **Upload results**, open an assessment and edit cells or use **Upload Excel/CSV**
  (download the template first); as `parent1@greenfield.demo` open **My children's results**.

Build the frontend for production (type-check + bundle):

```powershell
cd web
npm run build
```

## 6b. Day 4: learning insights and the AI agent
- Migration `AnalyticsAndAI` is applied on the next API start. No new seed data: insights are computed from the
  Day 3 scores. In each demo class, 4 students strong overall are weak in Mathematics: Algebra.
- **AI key (optional).** Insights work without it; "Suggest interventions" needs it. Get a free key at
  https://aistudio.google.com/apikey, then run (single quotes, your key in place of YOUR_KEY):

  ```powershell
  dotnet user-secrets set "AI:Gemini:ApiKey" 'YOUR_KEY' --project src/ResultGen.Api
  ```

  Never put the key in appsettings or commit it.
- **Switching models (no code change).** In `src/ResultGen.Api/appsettings.Development.json` (or user-secrets):

  ```json
  "AI": {
    "Model": "gemma-4-26b-a4b-it",
    "FallbackModel": "gemini-3-flash-preview",
    "TimeoutSeconds": 20,
    "FallbackTimeoutSeconds": 25
  }
  ```

  These are the defaults. `"FallbackModel": ""` turns the backup off. If the primary is busy (HTTP 5xx/429) or
  slow, the backup answers once and the plan shows "answered by ..." (ADR-0011). Other settings:
  `RequestsPerMinutePerSchool` (20), `JsonMode` (false).
- **Live AI test (opt-in).** `dotnet test` never calls the internet: the live test is reported as skipped. To run
  it against the real model (uses your AI quota), in PowerShell:

  ```powershell
  $env:RUN_LIVE_AI_TESTS = "1"; dotnet test tests/ResultGen.IntegrationTests --filter LiveAiSmokeTests --logger "console;verbosity=detailed"; Remove-Item Env:RUN_LIVE_AI_TESTS
  ```

  The output line shows which model answered, whether the fallback was used, latency and tokens.
- Try it as `teacher1@greenfield.demo`: **Learning insights** (JSS 2A · Mathematics), click a student for the
  evidence, then **Suggest interventions** and review the plan under **AI reviews**.

## 7. Database migrations

`dotnet-ef` is a local tool: after cloning, run `dotnet tool restore` once.

```powershell
dotnet tool restore
```

Add a migration after changing entities or configurations, then read the generated file:

```powershell
dotnet ef migrations add <Name> --project src/ResultGen.Infrastructure --startup-project src/ResultGen.Api --output-dir Persistence/Migrations
```

Apply migrations to `resultgen_dev` without starting the API:

```powershell
dotnet ef database update --project src/ResultGen.Infrastructure --startup-project src/ResultGen.Api
```

To start again from an empty development database (this deletes all data in `resultgen_dev`):

```powershell
dotnet ef database drop --project src/ResultGen.Infrastructure --startup-project src/ResultGen.Api
```

## 8. Repository layout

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

Package versions (Day 2 additions): Microsoft.EntityFrameworkCore 10.0.16,
Microsoft.Extensions.Identity.Stores 10.0.16, Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.16,
FluentValidation 12.2.0, Microsoft.Extensions.TimeProvider.Testing 11.1.0 (tests); frontend MUI 9.6,
TanStack Query 5, React Router 8.

Package versions (Day 1): Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4,
Microsoft.EntityFrameworkCore.Design 10.0.16, Microsoft.AspNetCore.OpenApi 10.0.15,
Scalar.AspNetCore 3.6.0, Microsoft.AspNetCore.Mvc.Testing 10.0.16, xunit 2.9.3. Frontend from
create-vite 9.4.1: React 19, Vite 8, TypeScript 7.
