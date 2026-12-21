# Learning note 03: Multi-tenancy with EF Core query filters

*Day 2, 21 December 2026. Decision: [ADR-0003](../../02-architecture/adr/0003-shared-schema-multi-tenancy.md)*

## What it is
**Multi-tenancy** means one running system serves several customers (*tenants*), here schools, while
each sees only its own data. We use the **shared-schema** model: all schools share the same tables, and
every school-owned row has a `SchoolId` column.

## Why
One database and one set of migrations is cheap to run on an 8 GB laptop and on modest hosting. The
risk of shared tables is a **data leak**: one query that forgets `WHERE SchoolId = ...` shows another
school's children. So the filter must not depend on developers remembering it.

## How it works in ResultGen
**1. Mark school-owned entities.** They implement `ITenantOwned { Guid SchoolId }`.

**2. Know the current school, from the server only.** At sign-in, `ResultGenClaimsPrincipalFactory`
reads the user's `SchoolMembership` and puts `rg:school_id` and `rg:school_role` claims into the
encrypted cookie. On each request `TenantContextMiddleware` copies them into a scoped `TenantContext`.
Nothing the browser sends (URL, body, headers) can change it.

**3. Filter every read automatically.** `ResultGenDbContext.OnModelCreating` loops over all entity types
and gives each `ITenantOwned` type the same filter:

```csharp
builder.Entity<TEntity>().HasQueryFilter(e => e.SchoolId == CurrentSchoolId);

public Guid CurrentSchoolId => tenant.SchoolId ?? Guid.Empty; // no school => matches nothing
```

Because `CurrentSchoolId` is a property of the DbContext, EF Core sends it as a SQL **parameter** that is
read again for every query. One cached model serves all schools. Filters also apply inside navigations
and subqueries, e.g. `s.Enrollments.Any(...)`.

**4. Guard every write.** `TenantSaveChangesInterceptor` runs just before `SaveChanges` and calls the pure
function `TenantWriteGuard.Apply` for each school-owned entry:
- **Added** with no `SchoolId`: stamp the current school.
- **Added/Modified/Deleted** for another school, or no current school: throw `TenantMismatchException`.

**5. Linking loads both ends through the filter.** To link a parent to a student, the service loads the
parent membership and the student through the filtered `DbSet`s. A student id from another school is
simply not found, so the API answers **404**, the same as a random id. It does not reveal that the
record exists.

## What it does not protect (yet)
- **Raw SQL** bypasses filters. We do not use raw SQL; if we ever do, it must filter by `SchoolId`.
- `IgnoreQueryFilters()` turns the filter off. It appears once, in the claims factory, because sign-in
  happens before a school is known. Search for it in code review.
- The database itself would accept a row whose `SchoolId` differs from its parent's. Hardening steps
  for later: composite foreign keys `(SchoolId, Id)`, and PostgreSQL **row-level security**.

## Alternatives
| Model | Isolation | Cost |
|---|---|---|
| Database per school | Strongest | N databases to migrate, back up and connect to |
| Schema per school | Strong | N schemas; EF model caching per schema is awkward |
| Shared schema + manual `Where` | Weakest | One forgotten filter = leak |
| **Shared schema + global filter + write guard** (ours) | Good, tested | One database |

## How we prove it
`tests/ResultGen.IntegrationTests/TenantIsolationTests.cs` signs in as a Greenfield admin against a real
PostgreSQL database and tries to read, update, enrol and link Riverside records. Every attempt must give
404, and the Riverside record must be unchanged afterwards.
