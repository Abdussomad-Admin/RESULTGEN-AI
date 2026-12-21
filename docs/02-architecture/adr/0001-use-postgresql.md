# ADR-0001: Use PostgreSQL as the relational database

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
ResultGen AI needs one relational database for all schools (shared schema, `SchoolId` per row),
accessed through Entity Framework Core 10 on .NET 10 LTS. The master prompt proposed MySQL.
In late 2026 the most widely used MySQL provider for EF Core (Pomelo) has no EF Core 10 release;
its latest version targets EF Core 9, which went out of support on 10 November 2026.

## Options considered
1. **MySQL + Pomelo**: familiar and popular, but no EF Core 10 build. Mixing versions builds, then fails at runtime.
2. **MySQL + Oracle MySql.EntityFrameworkCore 10**: vendor-backed, but a different API and weaker
   query translation, with less community material.
3. **MySQL + Microting fork of Pomelo**: EF Core 10 builds, but maintained mainly by one company.
4. **PostgreSQL + Npgsql.EntityFrameworkCore.PostgreSQL**: EF Core support ships with each EF
   release. Strong JSON support (useful for storing structured AI outputs), and good indexing options.

## Decision
Use **PostgreSQL** with the **Npgsql** EF Core provider.

## Consequences
- Easier: staying on current EF Core versions, storing validated AI output as `jsonb`, finding docs
  and examples, running integration tests with Testcontainers.
- Harder: small SQL dialect differences from MySQL (for example identifier quoting and case
  sensitivity). Hosting must offer PostgreSQL, which all major providers do.
- To watch: the version of PostgreSQL we target (to be pinned in the developer setup guide).

## Learning notes
**What is a database provider?** EF Core itself does not know any specific database. A *provider*
is a plug-in package that translates EF Core's LINQ queries and migrations into one database's SQL
dialect. That is why the provider's quality and update speed matter as much as the database itself.
