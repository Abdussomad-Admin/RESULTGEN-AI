# Day 3 Plan: Topics, Assessments, Grading, Results and Report Cards

**Status:** Approved by Abdulqayyum, 21 December 2026
**Requirements covered:** FR-3.1 to FR-3.5, FR-4.1 to FR-4.5, NFR-1, plus groundwork for FR-5 and FR-7

## 1. Goal
By the end of Day 3, a teacher can enter scores (or import a CSV) broken down by topic, and an admin can see the class results with grades and positions, publish them, and download PDF report cards. Every number is calculated by tested C# code.

## 2. The key idea: topic sections inside each assessment
A term assessment (e.g. JSS 2A Mathematics, First Term, **Exam /60**) is split into **sections**, each tied to a topic: Algebra /20, Geometry /20, Statistics /20. Teachers enter a score per section. The component score is the sum of its sections. If a teacher doesn't want topic detail, the assessment has one section with no topic. It still works for results, but gives no gap evidence (FR-5.4).

This one design feeds both **results** (totals, grades, positions) and **learning intelligence** (topic mastery on Day 4) from the same scores, with no double entry.

## 3. New tables
| Entity | Key fields | Rules |
|---|---|---|
| Topic | SchoolId, SubjectId, Name, Order | unique (SubjectId, Name) |
| AssessmentComponent | SchoolId, Code ("CA", "EXAM"), Name, MaxScore, Order | A school's components must add up to 100. Default CA 40 + Exam 60 |
| Assessment | SchoolId, TermId, SchoolClassId, SubjectId, ComponentId?, Kind (TermComponent or Diagnostic), Title, Date, MaxScore, Status (Open or Locked) | one TermComponent per (term, class, subject, component). **Diagnostic** assessments (reassessments for the intervention loop) never count toward term results |
| AssessmentSection | AssessmentId, TopicId?, MaxScore, Order | section maxima must add up to the assessment's MaxScore |
| SectionScore | SchoolId, SectionId, StudentId, Score (decimal 5,2, empty = absent) | unique (SectionId, StudentId), 0 <= score <= section max |
| GradingScheme | SchoolId, Name, Type (SchoolTerm; WAEC comes later), IsDefault | one default per school |
| GradeBand | SchemeId, MinScore, Grade, Remark | bands must cover 0 to 100 with no gaps or overlaps |
| ResultSheet | SchoolId, TermId, SchoolClassId, Status (Draft or Published), PublishedAt, PublishedBy, GradingSchemeId | one per (term, class) |
| StudentSubjectResult / StudentTermSummary | snapshot rows written **at publish time** | see rule R7 |

## 4. Calculation rules (please check these, they are your school rules)
- **R1 Subject total** = sum of component scores (CA + Exam), out of 100, stored to 2 decimal places.
- **R2 Grade** = the band with the highest MinScore that is <= total. Example bands: 70 A, 60 B, 50 C, 45 D, 40 E, 0 F. So 69.5 is a B and 70 is an A. No rounding tricks: the boundary is exact.
- **R3 Default bands** (editable per school): A 70-100 Excellent, B 60-69 Very Good, C 50-59 Good, D 45-49 Fair, E 40-44 Pass, F 0-39 Fail.
- **R4 Missing score:** if any component of a subject has no score, that subject is **Incomplete**. It is not graded and is left out of the average, and the report card shows it clearly. A score of 0 is a real score, while blank means absent.
- **R5 Average** = sum of complete subject totals / number of complete subjects, to 2 decimal places.
- **R6 Position** uses "competition ranking" by average: 1, 2, 2, 4 (ties share a position, and the next position is skipped). Students with no complete subjects are not ranked. Subject positions within the class follow the same rule.
- **R7 Publishing takes a snapshot.** Draft results are calculated live. Publishing freezes them (plus the grading scheme used), so a later change to bands or scores can't silently change a report card that parents have already seen. To change published results, an admin unpublishes them (audited), edits, and republishes.

## 5. CSV import (FR-3.5)
- One file per assessment. The app gives a downloadable template, for example: `AdmissionNumber,Algebra (20),Geometry (20),Statistics (20)`, pre-filled with the class list.
- Upload, then a preview shows every row with errors highlighted: unknown student, student not in this class, score above the maximum, not a number, duplicate row. Blank = absent.
- **Nothing is saved until the preview has no errors and the teacher confirms.** Then everything is saved in one database transaction, so it's all or nothing. The import is audit-logged.
- Limits: .csv only, at most 2 MB, at most 2,000 rows. Parsed with **CsvHelper**.

## 6. PDF report card (FR-4.5)
- **QuestPDF** (C# code describing the layout). It's free under its Community licence for organisations with under US$1M annual revenue. This is noted in an ADR, to be rechecked before any commercial use.
- Contents: school name, student, class, session and term, a table of subjects (CA, Exam, Total, Grade, Remark, Subject position), total, average, position "out of N", the grading key, and empty comment lines for the form teacher and principal.
- Parents can download only **published** results. Admins and teachers can preview drafts, which are watermarked "DRAFT".

## 7. Permissions
Teachers enter and import scores only for their **assigned** class and subject (scores.enter, scores.import). Only admins edit grading and publish (school.manage, results.publish). Parents see only their own children's published results.

## 8. API (under /api/v1)
`subjects/{id}/topics`, `assessment-components`, `grading-schemes` (+ bands), `assessments` (+ sections), `assessments/{id}/scores` (GET grid, PUT batch), `assessments/{id}/import/template`, `assessments/{id}/import/preview`, `assessments/{id}/import/commit`, `results/{termId}/{classId}` (draft or published broadsheet), `.../publish`, `.../unpublish`, `report-cards/{termId}/{studentId}.pdf`.

## 9. Screens
Topics (per subject), Grading settings (components + bands, with live validation), Assessments (by term, class and subject, with the topic section builder), **Score entry grid** (MUI X Data Grid, free MIT version, with keyboard entry and inline validation), CSV import with preview, Results broadsheet with Publish, and Report card download. Parents get "My children's results".

## 10. Demo seed
Topics for all 5 subjects (e.g. Mathematics: Number, Algebra, Geometry, Statistics). First Term CA and Exam assessments with topic sections for both schools, and generated scores with a **deliberate, realistic pattern**: a group of students strong overall but weak in Algebra, ready for Day 4's gap detection. All fictional, and the code says so.

## 11. Tests
- **Unit (the most important today):** totals, grade boundaries (39.99, 40, 69.99, 70, 100), incomplete subjects, averages, ties (1, 2, 2, 4), unranked students, band validation (gaps and overlaps), section sum validation, CSV parsing (all the error types), snapshot on publish.
- **Integration:** a teacher can't enter scores for an unassigned class (403) or another school (404); an import with one bad row saves nothing; parents see published results and get 404 for drafts; the PDF endpoint returns a real PDF; grading changes after publishing don't change the snapshot.

## 12. New packages
`CsvHelper`, `QuestPDF` (backend); `@mui/x-data-grid` (frontend).

## 13. Docs
ADR-0006 QuestPDF for report cards, ADR-0007 results snapshot on publish. Learning notes: 06 decimal vs double for scores, 07 database transactions and all-or-nothing imports, 08 ranking algorithms and QuestPDF basics. Update the ER diagram.
