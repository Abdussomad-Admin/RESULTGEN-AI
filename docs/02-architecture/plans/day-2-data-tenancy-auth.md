# Day 2 plan: data model, school isolation, sign-in, admin screens

**Status:** Approved by Abdulqayyum, 21 December 2026
**Covers:** FR-1.1 to FR-1.6, FR-2.1 to FR-2.6, NFR-2, NFR-3 ([product requirements](../../01-product/product-requirements.md))

## 1. Goal
A school admin can sign in and set up academic sessions, terms, classes, subjects, students, teacher
assignments and parent links. Automated tests prove that one school can never see another school's data.

## 2. Data model
Every school-owned table has `SchoolId`. Ids are `Guid.CreateVersion7()` (time-ordered GUIDs, which index well).

| Entity | Fields | Unique |
|---|---|---|
| School | Name, Slug | Slug |
| AppUser : IdentityUser&lt;Guid&gt; | FullName | (Identity) |
| SchoolMembership | SchoolId, UserId, Role (SchoolAdmin, Teacher, Parent) | (SchoolId, UserId) |
| AcademicSession | SchoolId, Name ("2026/2027"), StartDate, EndDate, IsCurrent | (SchoolId, Name) |
| Term | SchoolId, AcademicSessionId, Name (First, Second, Third), StartDate, EndDate, IsCurrent | (AcademicSessionId, Name) |
| SchoolClass | SchoolId, Name ("JSS 2A"), Level ("JSS 2") | (SchoolId, Name) |
| Subject | SchoolId, Name, Code | (SchoolId, Code) |
| Student | SchoolId, AdmissionNumber, FirstName, LastName, Gender, DateOfBirth?, PseudonymCode ("S-104") | (SchoolId, AdmissionNumber), (SchoolId, PseudonymCode) |
| Enrollment | SchoolId, StudentId, SchoolClassId, AcademicSessionId | (StudentId, AcademicSessionId) |
| TeacherAssignment | SchoolId, TeacherUserId, SchoolClassId, SubjectId, AcademicSessionId | all four |
| ParentStudentLink | SchoolId, ParentUserId, StudentId | (ParentUserId, StudentId) |
| AuditLog | SchoolId, UserId, Action, EntityType, EntityId, OccurredAt, Details (jsonb) | index (SchoolId, OccurredAt) |

A teacher is a user with the Teacher role (no separate table). A PlatformAdmin role exists only for
seeding and is never shown in the school UI. Topics, assessments and scores are Day 3.

## 3. Tenancy (school isolation)
- At sign-in a custom `IUserClaimsPrincipalFactory` adds `school_id` and `role` claims. If a user has
  several memberships, the first one (oldest) is used for now; choosing a school is later work.
- A scoped `ITenantContext` reads the school id from the claims.
- Entities implement `ITenantOwned { Guid SchoolId }`. The DbContext applies a global query filter to
  every `ITenantOwned` type with a loop in `OnModelCreating`.
- A SaveChanges interceptor stamps `SchoolId` on added entities and throws if an entity's `SchoolId`
  differs from the current school.
- Linking records loads both sides through the filtered context, so another school's records give 404.

## 4. Authentication and authorisation
- ASP.NET Core Identity with `MapIdentityApi` under `/api/auth`, cookie sign-in (`login?useCookies=true`).
- Lockout after 5 failed attempts. Cookie HttpOnly, Secure, SameSite=Strict. The API returns 401/403
  instead of redirecting to a login page. The built-in rate limiter protects login.
- Static role to permission map exactly as in [roles-and-permissions.md](../../01-product/roles-and-permissions.md).
  `[HasPermission("...")]` attribute backed by a policy provider. Assigned/Linked scope checks happen in services.
- No public sign-up: the register endpoint is not exposed. Admins create teacher and parent users.

## 5. API (`/api/v1`)
sessions, terms, classes, subjects, students (paged + search), enrollments, teacher-assignments,
parent-links, users (admin creates teachers/parents), me. Errors are ProblemDetails. FluentValidation
validators with tests. Business logic in Core services, thin controllers. Core is organised by module
folders: Tenancy, Identity, Academic, Students, Audit. User creation and other sensitive actions are audited.

## 6. Frontend
MUI (`@mui/material`, Emotion, icons), TanStack Query, React Router. Screens: Login, app shell with a
role-based menu, Sessions and Terms, Classes, Subjects, Students (list, add, enrol), Teacher
assignments, Parent links. Clean, accessible, labelled fields.

## 7. Seed data (Development only, idempotent)
Two fictional schools, "Greenfield College" and "Riverside Academy". Each has 1 admin, 2 teachers,
2 parents (emails like `admin@greenfield.demo`), the 2026/2027 session with 3 terms (First is current),
JSS 2A and JSS 2B, 5 subjects (Mathematics, English Language, Basic Science, Social Studies, Civic
Education), about 40 students with generated Nigerian names, enrolments, teacher assignments, parent
links and pseudonym codes. The password comes from `Seed:DemoPassword` in user-secrets (user seeding
is skipped with a warning if it is missing). Plus one PlatformAdmin.

## 8. Tests
- Unit: validators, permission map, tenant stamping and guard.
- Integration against a real PostgreSQL database `resultgen_test`. The connection string is read from
  the API's user-secrets with the database name replaced; tests are skipped with a clear message if
  it is missing. Cases: a School A user reading, updating or linking School B records gets 404 while
  B's data still exists; a parent creating a student gets 403; anonymous gets 401; lockout after 5
  bad logins; the health test still passes.

## 9. Migration
EF Core migration `InitialAcademicStructure`, applied to `resultgen_dev` when the connection string is set.
