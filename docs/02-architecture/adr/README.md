# Architecture Decision Records (ADRs)

**What is an ADR?** A short document that records one important technical decision: the context,
the options considered, what we chose and the consequences. ADRs exist so that months later you
(or a hackathon judge) can see *why* the system is built the way it is, not just *how*.

Rules: one decision per file, numbered in order (`0001-...md`), never deleted. A changed decision
gets a new ADR that supersedes the old one.

| ADR | Decision | Status |
|---|---|---|
| 0000 | Template | n/a |
| [0001](0001-use-postgresql.md) | Use PostgreSQL as the relational database | Accepted |
| [0002](0002-modular-monolith.md) | Modular monolith with three backend projects | Accepted |
| [0003](0003-shared-schema-multi-tenancy.md) | Shared-schema multi-tenancy with SchoolId and EF Core query filters | Accepted |
| [0004](0004-identity-cookie-auth-permissions.md) | ASP.NET Core Identity, cookies and permission-based authorisation | Accepted |
| [0005](0005-mui-for-ui.md) | MUI as the React component library | Accepted |
| [0006](0006-questpdf-report-cards.md) | QuestPDF for PDF report cards (Community licence, recheck before commercial use) | Accepted |
| [0007](0007-results-snapshot-on-publish.md) | Freeze results as a snapshot when they are published | Accepted |
| [0008](0008-ichatclient-gemma-gemini.md) | Model access through IChatClient, with Gemma on the Gemini API | Accepted |
| [0009](0009-ai-output-is-a-pending-recommendation.md) | AI output is a pending recommendation that a person must review | Accepted |
| [0010](0010-synchronous-ai-calls-for-the-mvp.md) | Synchronous AI calls for the MVP | Accepted |
| [0011](0011-ai-model-fallback.md) | Fall back to a second model when the primary is busy | Accepted (default pending owner review) |
| [0012](0012-measured-change-not-proof-of-cause.md) | Show an intervention's measured change, never claim it caused it | Accepted |
| [0013](0013-background-ai-jobs.md) | Run AI requests as background jobs (table + BackgroundService) | Accepted |
| [0014](0014-deployment-render-neon.md) | Deploy one Docker image to Render, with PostgreSQL on Neon | Accepted |
| [0015](0015-central-ai-orchestrator.md) | A central AI orchestrator in plain C# | Accepted |
| [0016](0016-student-logins.md) | Student logins that open only the student's own page | Accepted |
| [0017](0017-question-level-mastery.md) | Marks per question, with topic sections calculated from them | Accepted |
| [0018](0018-school-onboarding.md) | A platform owner creates schools and invites their admins by a one-time link | Accepted |
| [0019](0019-releases-and-notifications.md) | Teachers release single tests, and people are told inside the app | Accepted |
| [0020](0020-password-links.md) | A school admin resets a forgotten password with a one-time link | Accepted |
| [0021](0021-reading-printed-sheets.md) | AI reads printed score sheets, and a person approves every mark | Accepted |

Decisions still to be recorded when they are made: background processing for long AI jobs (see ADR-0010).
