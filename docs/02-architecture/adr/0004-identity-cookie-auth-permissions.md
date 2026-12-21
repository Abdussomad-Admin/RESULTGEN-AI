# ADR-0004: ASP.NET Core Identity, cookie authentication and permission-based authorisation

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
Users sign in with email and password (FR-1.2), with hashed passwords and lockout. The only client is our
own React app served from the same site. Endpoints must be authorised server-side (NFR-3), and roles
will grow (Principal, Form Teacher) after the MVP.

## Options considered
1. **External identity provider** (Entra ID, Auth0, Keycloak): strong features, but setup time, cost or
   another process to run.
2. **Identity + JWT bearer tokens**: common for mobile/third-party clients, but tokens in browser storage
   are exposed to XSS and need refresh handling.
3. **Identity + cookies via `MapIdentityApi`**: password hashing, lockout and login endpoints out of the
   box; an HttpOnly cookie that JavaScript cannot read.

## Decision
ASP.NET Core Identity with `MapIdentityApi<AppUser>()` under `/api/auth`, cookie sign-in
(`/api/auth/login?useCookies=true`). Cookie HttpOnly, Secure, SameSite=Strict. Lockout after 5 failures.
The login endpoint is rate-limited. The public register endpoint is blocked; admins create users.
Authorisation checks **permissions** (`[HasPermission("students.manage")]`), resolved from a static
role-to-permission map that mirrors `docs/01-product/roles-and-permissions.md`.

## Consequences
- No tokens in JavaScript. SameSite=Strict blocks cross-site requests from sending the cookie, which is
  our CSRF protection for the JSON API in the MVP; full anti-forgery tokens are a hardening step.
- The API must return 401/403 instead of redirecting to a login page (configured on the cookie events).
- Adding a role is a change to the map, not to controllers. Scope (Assigned, Linked) is checked in services.

## Learning notes
See [learning note 04](../../09-guides/learning-notes/04-identity-cookies-and-permissions.md).
