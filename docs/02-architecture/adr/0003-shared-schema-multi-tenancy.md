# ADR-0003: Shared-schema multi-tenancy with SchoolId and EF Core global query filters

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
Many schools use one system (FR-1.1) and a user must never see another school's data (FR-1.4, NFR-2).
We need an isolation model that is safe by default, testable, and cheap to run.

## Options considered
1. **Database per school**: strongest isolation, but migrations and connections multiply with every school.
2. **Schema per school**: similar operational cost, and EF Core model caching per schema is awkward.
3. **Shared schema, `SchoolId` column, manual `Where` clauses**: simple, but one forgotten filter leaks data.
4. **Shared schema, `SchoolId` column, EF Core global query filters + SaveChanges guard**: the filter is
   applied automatically to every query on a school-owned entity; writes are stamped and checked.

## Decision
Option 4. Every school-owned entity implements `ITenantOwned`. The DbContext adds a global query filter
`e => e.SchoolId == currentSchoolId` to all of them in one loop. A SaveChanges interceptor stamps
`SchoolId` on new entities and throws if an entity belongs to a different school. The current school
comes from the signed-in user's claims, never from request data.

## Consequences
- Isolation is the default: code has to opt out explicitly (`IgnoreQueryFilters`) to cross schools, which
  is easy to search for in review.
- Records from another school simply do not exist for the caller, so they get 404, not 403, which also
  avoids revealing that an id exists.
- Raw SQL bypasses the filters; it must include `SchoolId` by hand.
- Later hardening (not in the MVP): composite foreign keys `(SchoolId, Id)` so the database itself rejects
  cross-school links, and PostgreSQL row-level security (RLS) as a second line of defence.

## Learning notes
See [learning note 03](../../09-guides/learning-notes/03-multi-tenancy-query-filters.md).
