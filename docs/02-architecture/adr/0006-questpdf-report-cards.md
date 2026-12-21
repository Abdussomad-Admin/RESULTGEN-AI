# ADR-0006: QuestPDF for PDF report cards

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
FR-4.5 needs a printable report card per student per term. It must be produced on the server, so parents
see exactly what the school published, and it must run on an 8 GB laptop without extra services.

## Options considered
1. **Headless browser (HTML to PDF, e.g. Playwright/Chromium)**: reuses web styling, but needs a
   browser process on the server (hundreds of MB of RAM, slow cold starts).
2. **iText / other commercial libraries**: mature, but AGPL or paid licences.
3. **QuestPDF**: a .NET library where the layout is C# code (rows, columns, tables). Fast, no external
   process, easy to unit-test. Free under its **Community licence** for organisations with under
   US$1M annual revenue.

## Decision
Use QuestPDF (`QuestPDF` NuGet) in `ResultGen.Infrastructure/Reports`, behind the Core interface
`IReportCardRenderer`. Core builds a `ReportCardModel` with every number already calculated; the renderer
only lays it out. `QuestPDF.Settings.License = LicenseType.Community` is set once at startup.

## Consequences
- Report cards render in milliseconds, in-process, with no extra memory-hungry service.
- Layout is code, so it is reviewed and versioned like any other code.
- **Licence check required before commercial use:** if ResultGen (or a school group using it) passes
  US$1M annual revenue, a paid QuestPDF licence is needed, or the renderer must be replaced. Because Core
  only knows `IReportCardRenderer`, replacing it touches one class.
- Drafts are watermarked "DRAFT"; parents can only download published results (ADR-0007).
