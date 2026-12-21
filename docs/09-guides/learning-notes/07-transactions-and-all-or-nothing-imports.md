# Learning note 07: database transactions and all-or-nothing imports

## What a transaction is
A transaction groups several changes so that the database applies **all of them or none** (the A,
"atomic", in ACID). If anything fails halfway, the database rolls back to how it was before.

```sql
BEGIN;
INSERT INTO "SectionScores" ...;   -- row 1
UPDATE "SectionScores" ...;        -- row 2
COMMIT;                            -- or ROLLBACK: nothing above is kept
```

## How EF Core uses them
`SaveChangesAsync()` already runs **every pending change in one transaction**. ResultGen relies on that:
the import adds, updates and deletes all its score rows in memory, then calls `SaveChangesAsync()` once.
If the database rejects one row (for example the `Score >= 0` check constraint), nothing is saved.

You need an explicit `BeginTransactionAsync()` only when you call `SaveChangesAsync()` more than once and
want all the calls to succeed or fail together. The import does not need that.

## The import flow (FR-3.5)
1. **Template:** `GET .../import/template` returns a CSV with the class list and any saved scores.
2. **Preview:** `POST .../import/preview` parses the file and checks every row. It saves nothing. The
   errors: unknown student, student not in this class, not a number, negative, above the maximum, more
   than 2 decimals, duplicate row, wrong or missing columns, empty file, more than 2,000 rows.
3. **Commit:** `POST .../import/commit` with the **same file**. The server checks it again (it never
   trusts that the preview happened) and saves only when there are no errors at all. Otherwise it answers
   `422 Unprocessable Entity` with the preview, and nothing is saved.

Checking twice is simpler and safer than keeping a "preview token" on the server: there is no state to
expire and no way to commit a file other than the one that was checked.

## Two layers of all-or-nothing
- **Business level:** one bad row means no rows are saved (`CsvPreview.IsValid`).
- **Database level:** the single `SaveChangesAsync()` transaction covers anything unexpected.

The integration test `Import_with_one_bad_row_saves_nothing` proves it: a file with one valid change
and one score of 99 out of 10 leaves the grid exactly as it was.

## Limits
Uploads are limited to `.csv`, 2 MB (`[RequestSizeLimit]` stops larger requests with 413 before they are
read) and 2,000 rows. Parsing uses CsvHelper, which handles quoted fields such as `"1,5"` correctly.
