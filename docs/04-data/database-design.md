# Database design

PostgreSQL 18 through EF Core. Tables and relationships: [entity-relationships.md](entity-relationships.md).

| Decision | Reason |
|---|---|
| One database, a `SchoolId` on every school-owned row | Simple to run for a few schools ([ADR-0003](../02-architecture/adr/0003-shared-schema-multi-tenancy.md)). A filter adds the school to every query, and a write for another school is refused |
| `numeric` for every mark | `double` cannot hold 0.1 exactly |
| Published results are copied into their own tables | A later correction cannot silently change a published report card ([ADR-0007](../02-architecture/adr/0007-results-snapshot-on-publish.md)) |
| Rules as unique indexes | One mark per student and section, one CA and one Exam per class, subject and term, one default grading scheme per school |
| Ids created in order (UUID version 7) | New rows go to the end of an index |
| Times in UTC | Shown in the reader's time zone |

**Indexes** start with the school or with the parent row, in the order the pages ask for data.

**Migrations** are in `src/ResultGen.Infrastructure/Persistence/Migrations`, one per feature. CI applies all of them to an empty
database on every push. The demo applies them when it starts; a real installation should back up first and apply them as its own step.

## Keeping and deleting
| Data | Kept |
|---|---|
| Marks, results, activity log | Until someone decides otherwise. There is no automatic deletion |
| A picture of a score sheet and its reading | Deleted when the sheet is imported or discarded |
| One-time links | Only a hash is stored; it stops working after use or when it expires |

**Still thin:** no retention periods, no deletion of a whole school, no tested restore from a backup, and no row-level security in
PostgreSQL itself. These are needed before real student data.
