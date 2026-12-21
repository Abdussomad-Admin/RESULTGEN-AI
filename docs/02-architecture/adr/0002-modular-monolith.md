# ADR-0002: Modular monolith with three backend projects

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
ResultGen AI must be demo-ready by 27 December 2026, built by one developer on an 8 GB RAM PC. It still
needs clear boundaries: results calculations must be testable without a database, and AI and
database code must not leak into the domain rules.

## Options considered
1. **Microservices**: independent deployment, but far more infrastructure (several processes, messaging,
   distributed data) than one person can run or test in a week, and heavy on memory.
2. **Single project**: fastest to start, but nothing stops domain code from depending on EF Core or HTTP.
3. **Clean Architecture with 4+ projects** (Domain, Application, Infrastructure, Api): strong separation,
   but more ceremony than the MVP needs.
4. **Modular monolith, 3 projects**: Core (domain + application services, organised by module folders),
   Infrastructure (EF Core, external services), Api (HTTP).

## Decision
A modular monolith with `ResultGen.Core`, `ResultGen.Infrastructure` and `ResultGen.Api`. Core references
nothing of ours; Infrastructure references Core; Api references both. Inside Core, code is grouped by
module folders (Tenancy, Identity, Academic, Students, Audit; later Assessment, Results, Insights, AI).

## Consequences
- One process and one database: simple to run, debug and deploy.
- The compiler enforces the dependency direction through project references.
- Modules share one DbContext; module boundaries are a convention inside Core, not separate assemblies.
  If a module later needs to be split out, its folder is the starting point.

## Learning notes
See [learning note 01](../../09-guides/learning-notes/01-solution-structure.md).
