# ADR-0014: Deploy one Docker image to Render, with PostgreSQL on Neon

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for the app to be online), implemented by Claude

## Context
The app has only run on one PC. Judges need a link they can open, and schools will need a hosted version later. The
budget is zero for now, and the hosting has to be simple enough for one student to run.

## Options considered
1. **Web app on a static host, API on another host.** Two addresses, so the strict same-site sign-in cookie
   (ADR-0004) would stop working without weakening it.
2. **Azure App Service and Azure Database for PostgreSQL.** A natural fit for .NET, but needs a card and more setup.
3. **One Docker image (API + web app) on Render, database on Neon.** Both have a free plan, and the image can move to
   any other container host unchanged.

## Decision
Option 3.
- The API serves the built web app from `wwwroot`. One address means no CORS, and the cookie stays
  `HttpOnly; Secure; SameSite=Strict`. An unknown `/api/...` address answers 404, never a web page.
- All settings come from environment variables. Outside Development, migrations (`Database:MigrateOnStartup`) and the
  fictional demo schools (`Seed:Enabled`) are **off** unless switched on.
- A connection to a database on another machine is always encrypted (SSL mode `Require` or stronger).
- The keys that protect the sign-in cookie are stored in the database. A container's disk is wiped at each restart,
  which would otherwise sign everyone out.
- Sign-in attempts are limited per client address. Behind Render, that address is read from Cloudflare's
  `CF-Connecting-IP`, because a client can add fake entries to `X-Forwarded-For`.
- `Demo:SharedAccounts` blocks password and two-factor changes, so one visitor cannot lock the others out of the demo.

## Consequences
- The free service sleeps after 15 minutes without visitors, and the next visit takes about a minute.
- Sleeping also pauses background AI jobs; they continue when the service wakes (ADR-0013).
- The cookie keys are not encrypted in the database. Anyone who can read the database could forge a sign-in, so
  before real schools use it the keys should be encrypted with a certificate or a key service.
- Migrating at start-up is safe with one instance. With several, migrations should be a separate step.
- **The demo is for fictional data only.** Real pupils' records need the steps in
  [security-and-privacy.md](../../06-security/security-and-privacy.md), a paid plan with backups, and an empty database.
