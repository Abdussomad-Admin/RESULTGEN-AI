# ResultGen AI

**From results to understanding.** ResultGen AI turns school results into evidence teachers and parents can act on:
topic-level learning gaps, teacher-approved AI support plans, plain-language parent reports, and an honest look at
what changed afterwards.

Built for ForgeHacks, December 2026. All schools, people and scores in this project are fictional.

![Learning insights: weakest topics and the students who need support](docs/images/learning-insights.jpg)

## What it does
- **Results:** score entry per topic or per question, Excel and CSV import with preview, configurable grading, positions, publishing and PDF report cards
- **Printed sheets:** AI reads a photo or PDF of a printed score sheet, and a teacher compares and approves every mark
- **Releases and notifications:** one click releases a test, and its students and parents are told
- **Learning insights:** topic mastery and gaps per student and class, with the assessments behind every number
- **Seven AI agents and one orchestrator:** a class review checks the assessments, explains performance and gaps, drafts a support
  plan and a learning path, and describes measured progress. Another agent drafts parent reports. Staff review every draft
- **Intervention tracking:** a frozen baseline, a reassessment and the measured change, with its limits stated
- **Progress over time:** marks across terms and sessions for teachers, parents and students, with topics that stay weak
- **Student page:** a student sees only their own published results, topics and approved learning path
- **Separate schools and roles:** administrators, teachers, parents and students see only what they should
- **School setup and activity log:** a platform owner invites a school's admin with a one-time link, and admins see who changed what

| Admin dashboard | Measured change after support |
|---|---|
| ![Admin dashboard](docs/images/admin-dashboard.jpg) | ![Measured change with its caveats](docs/images/intervention-measured-change.jpg) |

## How it works
**Numbers come from code. Words come from AI. Decisions come from teachers.**

```mermaid
flowchart LR
    UI[React web app] --> API[ASP.NET Core API]
    API --> CALC[Tested calculators]
    CALC --> DB[(PostgreSQL)]
    API --> JOB[Background AI job]
    JOB -->|evidence, no names| AI[Gemma 4, Gemini Flash as backup]
    AI --> VAL[Validator]
    VAL -->|Pending draft| STAFF[Staff review]
```

More: [presentation](docs/10-presentation/hackathon-presentation.md) ·
[agents](docs/03-ai/multi-agent-architecture.md) · [decisions (ADRs)](docs/02-architecture/adr/)

## Measured, not claimed (tests 26 December, the rest 24 December 2026)
| | Result |
|---|---|
| Tests | 286 unit and 112 integration tests pass; 6 opt-in tests are skipped by default |
| AI quality | 17 of 17 completed evaluation runs were valid |
| AI availability | Only 17 of 60 runs on the free tier got an answer; real use needs paid or self-hosted capacity |
| Speed | 100 simulated people at once, 3 schools, 3,000 students, one laptop: 95% of each page's requests within 321 ms, none failed. The live demo server was not load-tested |

Details: [AI evaluation](docs/03-ai/ai-evaluation.md) · [performance](docs/08-quality/performance.md) ·
[security and privacy](docs/06-security/security-and-privacy.md)

**Not ready for real student data yet:** only a demo with fictional data is online. It has had no outside security review, and needs a
data-protection review, paid hosting and tested backups first.

## Run it
You need Windows, the .NET 10 SDK, Node.js and PostgreSQL 18. Set your database password and demo password once, as described in
the [setup guide](docs/09-guides/developer-setup.md), then double-click **`start-dev.cmd`**, or run:

```powershell
powershell -ExecutionPolicy Bypass -File .\start-dev.ps1
```

The app opens at http://localhost:5173 (or the next free port), and the script prints the demo accounts. The AI features need a free Gemini API key;
everything else works without one. Stop it with `stop-dev.cmd`.

Run the tests with:

```powershell
dotnet test
```

### Put it online
One Docker image holds the API and the web app. The [deployment guide](docs/07-operations/deployment-guide.md) sets up the
fictional-data demo on Render and Neon, step by step.

## AI-use disclosure
- **Building it:** AI coding tools (Claude Code) wrote most of the code, tests and documentation, directed and approved by
  Abdulqayyum. The [work log](docs/10-presentation/hackathon-work-log.md) lists the commits by day.
- **Inside the product:** Gemma 4 and Gemini 3 Flash draft plans and reports. They never calculate marks. They receive no
  student names, except when a teacher uploads a picture of a sheet that shows them. Use fictional data for that.

## Documentation
Using the app: [user guide](docs/09-guides/user-guide.md). For everything else, start with the [documentation index](docs/README.md).
