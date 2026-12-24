# Hackathon work log

Everything in this repository was built during the hackathon. The list comes from the git history (author dates,
Nigerian time). Planned "days" and calendar days differ because the first day covered several.

AI coding tools wrote most of the code and documents, directed and approved by Abdulqayyum. See the README.

## Monday 21 December: 33 commits

Discovery and requirements, then the working base: school-isolated data model, sign-in and permissions, dashboards, results with CSV import and PDF report cards, topic insights and the first AI agent. This covered the planned work of Days 1 to 4.

| Commit | What |
|---|---|
| `6f8800f` | docs: Phase 0 greenfield discovery report, docs skeleton, ADR-0001 PostgreSQL |
| `150719e` | docs: Phase 1 product vision, MVP requirements, roles and permissions |
| `2d6bfa8` | chore: scaffold .NET 10 solution, test projects and health endpoint |
| `032d6fe` | chore: scaffold React + Vite + TypeScript frontend |
| `99bed00` | docs: Day 2 plan and ADRs 0002-0005 |
| `009de64` | feat(db): school-isolated data model, Core services and initial migration |
| `6aa10a5` | feat(auth): Identity cookie sign-in, permission policies and /api/v1 endpoints |
| `29bd861` | test: permission map, tenant guard, validators and PostgreSQL isolation tests |
| `0f6d9cc` | feat(web): MUI sign-in, role-based app shell and school setup screens |
| `ada0ed0` | docs: Day 2 learning notes, ER diagram and setup guide |
| `7a725bd` | feat(api): dashboard summary endpoint with scoped counts and setup checklist |
| `3ae236a` | feat(web): dark glass MUI theme, Inter font and GlassPanel |
| `b95ea78` | feat(web): glass sidebar with school card and current term, restyled sign-in |
| `30963be` | feat(web): dashboard with live counts, students-per-class chart, term gauge and setup checklist |
| `3da5d9b` | docs: learning note 05 on the UI theme and glass design |
| `701b017` | fix(web): page now updates after sign-in and sign-out |
| `712b4c2` | fix(dev): sign-in no longer fails with 'Failed to fetch' when the API redirects to HTTPS |
| `1f6c453` | docs: Day 3 plan |
| `a054a44` | feat(db): topics, assessments with topic sections, scores, grading and result snapshots |
| `0e77986` | feat(results): pure result calculator, grading setup, assessments, publish snapshot |
| `12667cc` | feat(import): score grid saving and all-or-nothing CSV import with preview |
| `2ec002a` | feat(pdf): QuestPDF report cards and Day 3 API endpoints |
| `76d6756` | test: result calculator, grading rules and CSV parsing (75 unit tests) |
| `d7adb80` | test: Day 3 integration tests for scores, CSV import, publishing and report cards |
| `6758e32` | feat(web): grading, topics, assessments, score grid with CSV import, results and parent views |
| `5126c00` | docs: ADR-0006 QuestPDF, ADR-0007 results snapshot, learning notes 06-08, Day 3 ER diagram |
| `3a168c5` | docs: Day 4 plan |
| `f120037` | feat(insights): topic mastery engine with evidence, gaps and class view |
| `358a7f0` | feat(db): AnalyticsAndAI migration (school gap threshold, AIExecutions, AIRecommendations) |
| `52cc7ea` | feat(ai): Teacher Intervention agent with validation, pseudonymised evidence and human review |
| `e25c185` | test: Day 4 insights and AI integration tests with a fake model, live smoke test and 5 saved eval cases |
| `d868a92` | feat(web): learning insights heatmap, student evidence drawer, AI review pages and pending reviews panel |
| `88944b8` | docs: ADR-0008 to 0010, learning notes 09-11, multi-agent architecture and agent contracts, Day 4 ER diagram |

## Tuesday 22 December: 6 commits

Live AI fixes and a backup model, then intervention tracking and the Parent Insight agent on the server.

| Commit | What |
|---|---|
| `d613483` | fix(ai): remove model thinking blocks before validation; keep API error messages in the web client; record live AI verification in ADR-0008 |
| `84d8706` | feat(ai): configurable fallback model when the primary is busy or slow; live AI test is opt-in |
| `ba76b01` | docs: Day 5 plan (approved) |
| `d3fa67a` | feat(interventions): intervention tracking with frozen baselines, diagnostic reassessment and measured change; learning dashboard API |
| `11eda97` | feat(ai): Parent Insight agent (parent-insight.v1) with validated parent-friendly output, review flow and parents' My children view |
| `bc495f3` | feat(db): migration ParentReportsAndInterventions |

## Wednesday 23 December: 8 commits

Screens and tests for interventions and parent reports, start and stop scripts, background AI jobs, the cross-school sweep test and security headers.

| Commit | What |
|---|---|
| `e664e57` | feat(seed): fictional JSS 2A Algebra intervention with a mixed reassessment; Day 5 unit and integration tests |
| `ceb1c7e` | feat(web): interventions pages, parent report review and drafting, My children, learning and child dashboard cards |
| `12f014c` | test(ai): opt-in live call for the Parent Insight agent; web: one support chip per topic |
| `8ef1926` | docs: ADR-0012 measured change, learning notes 12-13, Parent Insight agent contract, Day 5 architecture and ER |
| `69ce93f` | chore(dev): start-dev stops old ResultGen servers first, new stop-dev; Day 6 plan; one-way-at-a-time guide |
| `f172d9c` | feat(ai): background AI jobs (202 + polling, BackgroundService, longer budget); interventions start on a chosen date with a dated baseline |
| `e1d764e` | docs: ADR-0013 background AI jobs |
| `6fda5bf` | security: endpoint-wide tenant sweep test, security headers (CSP, nosniff, referrer, frame), HSTS outside Development |

## Thursday 24 December: 3 commits

AI evaluation, performance measurement and the dashboard fix that came from it, a fix for random test failures, security checks and submission documents.

| Commit | What |
|---|---|
| `ef1d1d8` | test(ai): evaluation harness with 12 fictional cases, check classification tests; sweep test no longer affects parent report tests |
| `65a38d7` | perf(dashboard): learning cards load all classes in a fixed number of queries; test database is recreated before the API starts (fixes random failures); opt-in 1,000-student measurement |
| `bfb6ba5` | docs: deadline is Sunday 27 December; correct weekdays in the day table |

Commits made after this file was written are in `git log`.
