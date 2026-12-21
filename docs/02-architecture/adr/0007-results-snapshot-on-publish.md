# ADR-0007: Freeze results as a snapshot when they are published

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
Results are calculated from section scores, components and grade bands, and all three can change.
Once parents have seen a report card, a later edit (a corrected score, a stricter grading key) must not
silently change what was published (Day 3 plan, rule R7; FR-4.4).

## Options considered
1. **Always calculate live**: simple, but published report cards could change without anyone noticing.
2. **Lock all inputs after publishing**: scores could be frozen, but grade bands are school-wide and
   would block every other class.
3. **Snapshot on publish**: while a sheet is Draft, results are calculated live. Publishing writes
   snapshot rows and keeps the grading key and components used, as JSON on the sheet.

## Decision
Option 3. `ResultSheet` (one per term and class) holds Status, PublishedAt/By, and jsonb copies of the
components, subjects and grade bands used. `StudentTermSummary` and `StudentSubjectResult` hold the frozen
numbers. Published sheets are read only from the snapshot. While a sheet is published, its CA/Exam scores
cannot change (409). To correct anything, an admin unpublishes (audited), edits and republishes.

## Consequences
- What parents saw is reproducible, even after grading changes (pinned by an integration test).
- Snapshot rows are also a fast source for Day 4 analytics (no recalculation needed).
- A little duplicated data, accepted for the audit value.
- Unpublishing deletes the snapshot; the audit log records who did it and when.
