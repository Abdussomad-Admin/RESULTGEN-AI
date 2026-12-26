# ADR-0021: AI reads printed score sheets, and a person approves every mark

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for document reading), implemented by Claude

## Context
Many schools keep printed score sheets. Typing them is slow. A wrong mark that nobody notices is worse than no help at all.

## Options considered
| | For | Against |
|---|---|---|
| **Gemini vision** | Already used here, free tier, understands tables in photos and PDFs | Pictures go to Google; often busy; its confidence is only its own opinion |
| Azure Document Intelligence | Made for tables, real confidence per word, regional processing | A new paid account and contract |
| Tesseract | Free, pictures stay on our server | Weak on tables and photos; heavy for a small server |

## Decision
Gemini Flash now, with Gemma as backup, behind the same `IAiModelProvider`. Look at Azure or Tesseract again before real schools use this.
- **The AI only copies.** Our tested code finds the student and marks doubtful cells: no match, name does not fit, empty, not a
  number, above the maximum, or low confidence.
- **Nothing is saved without a person.** The teacher sees the picture beside the marks, corrects them, confirms the comparison and
  approves. Saving uses the same rules as typing. An empty cell never clears a saved mark.
- The class list is never sent. The picture itself shows names, so they do reach Google.
- Files are PNG, JPG or PDF up to 5 MB, checked by their first bytes. They are kept in the database with the school's id, open only to
  people who may enter those scores, and **deleted with the reading when the sheet is imported or discarded**.
- The feature is off unless `AI:SheetReading` is on. It is on by default only where the fictional demo data is.

## Consequences
- **Fictional data only** until a school has done its data-protection review (Nigeria Data Protection Act) and has an agreement with
  the provider. Free tiers may use what is sent to improve their products.
- Handwriting is out of scope. It is neither tested nor promised.
- One clean, printed, fictional sheet of 15 students was read without a mistake as a photo and as a PDF. That is one sheet, not an accuracy rate.
- A sheet nobody finishes stays stored until it is discarded. Automatic deletion after some days is still to be built.
