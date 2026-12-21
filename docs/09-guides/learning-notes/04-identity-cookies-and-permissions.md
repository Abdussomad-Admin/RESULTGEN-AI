# Learning note 04: Identity, cookies and permission-based authorisation

*Day 2, 21 December 2026. Decision: [ADR-0004](../../02-architecture/adr/0004-identity-cookie-auth-permissions.md)*

## What it is
- **ASP.NET Core Identity** stores users, hashes passwords (PBKDF2 with a per-user salt and many
  iterations), tracks failed logins and locks accounts.
- **`MapIdentityApi<AppUser>()`** adds ready-made JSON endpoints (`/login`, `/manage/info`, ...).
- **Cookie authentication**: after a successful login the server sends an encrypted, signed cookie. The
  browser returns it on every request; the server decrypts it to get the user's claims.
- **Authorisation** decides what an authenticated user may do. We check **permissions**
  (`students.manage`) rather than role names.

## Why
- Our only client is our own web app on the same site, so a cookie is the simplest secure choice: an
  **HttpOnly** cookie cannot be read by JavaScript, so a cross-site scripting bug cannot steal it.
  Tokens kept in `localStorage` can be stolen that way.
- Permissions keep endpoints stable when roles change. Adding a "Form Teacher" role later means adding
  a row to the map, not editing controllers.

## How it works in ResultGen
**Sign-in:** `POST /api/auth/login?useCookies=true` with `{ email, password }`. Identity checks the hash.
After 5 failures the account is locked for 15 minutes (`Lockout.MaxFailedAccessAttempts = 5`). A rate
limiter allows 10 auth requests per minute per IP address. On success, `ResultGenClaimsPrincipalFactory`
adds the school and role claims, and the cookie `rg.auth` is set with:

| Setting | Effect |
|---|---|
| `HttpOnly` | JavaScript cannot read it |
| `Secure` | Only sent over HTTPS (browsers treat `localhost` as secure, so development works) |
| `SameSite=Strict` | Not sent with requests started by other sites, which blocks CSRF for this API |

**No public sign-up:** the `/api/auth/register` endpoint returns 404. Admins create accounts through
`POST /api/v1/users`.

**401 vs 403:** not signed in gives **401**; signed in but lacking the permission gives **403**. The
cookie's default "redirect to a login page" behaviour is replaced, because this is a JSON API.

**Permission checks, two layers:**
1. On the endpoint: `[HasPermission(Permissions.StudentsManage)]`. The attribute stores a policy name
   `permission:students.manage`; `PermissionPolicyProvider` builds that policy on demand, and
   `PermissionHandler` checks the role claim against `RolePermissions`.
2. In the service: `tenant.RequireScope(Permissions.StudentsView)` returns the **scope**: School (admin
   sees everyone), Assigned (teacher sees students in classes they teach), Linked (parent sees their
   own children). The service filters the query by that scope.

```csharp
[HttpPost]
[HasPermission(Permissions.StudentsManage)]
public async Task<ActionResult<StudentDto>> Create(CreateStudentRequest request, CancellationToken ct) =>
    StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));
```

`RolePermissionsTests` pins the map to the table in `docs/01-product/roles-and-permissions.md`, so the
code and the document cannot drift apart without a failing test.

## Alternatives
| Option | Why not now |
|---|---|
| JWT bearer tokens | Needed for mobile or third-party clients; adds refresh-token handling and XSS exposure in a browser |
| External identity provider (Entra ID, Auth0, Keycloak) | Strong, but setup time, cost or another process on an 8 GB machine |
| Role checks (`[Authorize(Roles = "Teacher")]`) | Simple, but every new role means editing many endpoints |

## Later hardening
Anti-forgery tokens in addition to SameSite, email confirmation and password reset by email, choosing
between several school memberships, and two-factor authentication for admins.
