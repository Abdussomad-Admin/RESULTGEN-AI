# Learning note 02: EF Core and migrations

*Day 2, 21 December 2026*

## What it is
**Entity Framework Core (EF Core)** is .NET's object-relational mapper. You write C# classes
(`Student`, `Enrollment`) and LINQ queries; EF Core turns the queries into SQL for the database
provider you plug in (here **Npgsql** for PostgreSQL) and turns rows back into objects.

A **migration** is a C# file that describes one step in the database schema's history ("create table
Students with these columns and indexes"). Migrations live in source control, so every developer and
every environment builds the same schema in the same order.

## Why we use it
- Same language as the rest of the backend, compile-time checked queries, no hand-written mapping code.
- Migrations give a reviewable, repeatable history of the schema instead of ad-hoc SQL scripts.
- Global query filters (learning note 03) give us school isolation by default.

## How it works inside
1. At startup EF Core builds a **model** from your classes plus configuration (`IEntityTypeConfiguration<T>`
   classes in `src/ResultGen.Infrastructure/Persistence/Configurations`). The model says which tables,
   columns, keys, indexes and relationships exist.
2. A `DbContext` instance is a **unit of work**: it tracks the objects you loaded or added (the
   *change tracker*). `SaveChangesAsync()` compares them with their original values and sends the
   needed `INSERT`/`UPDATE`/`DELETE` statements in one transaction.
3. `dotnet ef migrations add Name` compares the current model with the last **model snapshot**
   (`ResultGenDbContextModelSnapshot.cs`) and writes the difference as `Up()` and `Down()` methods.
4. `dotnet ef database update` (or `Database.MigrateAsync()`) runs every migration that is not yet listed
   in the database's `__EFMigrationsHistory` table.

## Alternatives
| Option | Trade-off |
|---|---|
| Dapper (micro-ORM) | Fast and explicit SQL, but you write all SQL and mapping, and have no global filters |
| Raw ADO.NET | Full control, most code, easiest to get SQL injection or mapping bugs |
| Database-first scaffolding | Good for existing databases; we are greenfield, so code-first is simpler |

## How ResultGen uses it
- `ResultGenDbContext` (Infrastructure) extends `IdentityDbContext`, so Identity's user tables live in
  the same database and migrations.
- Core services talk to `IResultGenDbContext`, which exposes provider-neutral `DbSet<T>`s. Core references
  the EF Core package but never Npgsql: PostgreSQL details stay in Infrastructure.
- Ids are `Guid.CreateVersion7()`: generated in .NET (no round trip), time-ordered so inserts append
  to the index instead of landing at random positions.
- Enums are stored as text (`HasConversion<string>()`), so the database stays readable ("Teacher",
  not `1`) and reordering an enum cannot silently change data.
- The first migration is `InitialAcademicStructure`. In Development the API applies pending migrations
  on startup; you can also run them yourself (see the developer setup guide).

```csharp
// A unique index that also enforces a business rule: one admission number per school.
b.HasIndex(x => new { x.SchoolId, x.AdmissionNumber }).IsUnique();
```

```powershell
dotnet ef migrations add AddTopics --project src/ResultGen.Infrastructure --startup-project src/ResultGen.Api --output-dir Persistence/Migrations
```

Always read a generated migration before committing it: it is the exact change the database will get.
