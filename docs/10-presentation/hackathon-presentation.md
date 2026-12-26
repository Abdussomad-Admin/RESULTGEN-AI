# ResultGen AI: from results to understanding

**ForgeHacks submission.** Deadline: Sunday 27 December 2026, 12:00 PM ET (6:00 PM WAT).

## The problem
A report card says a student scored 65% in Mathematics. It does not say that they are strong in Geometry and lost in
Algebra. Teachers with large classes rarely have time to work that out by hand, parents get numbers they cannot act
on, and few schools check whether extra lessons were followed by better scores.

## What it does
1. **Results done properly.** Score entry and CSV import, grades, positions and PDF report cards.
2. **Topic gaps with evidence.** "Algebra 33%, from 2 assessments", per student and per class.
3. **Seven AI agents, with a teacher in charge.** One orchestrator runs them in order: they explain performance and gaps,
   draft support plans, learning paths and parent reports, and describe measured progress. Nothing is used or shown to parents until staff approve it.
4. **Honest follow-up.** Reassess and see the measured change, with its limits stated on the page.

## The idea that holds it together
**Numbers come from code. Words come from AI. Decisions come from teachers.**

## Architecture

```mermaid
flowchart TB
    subgraph Browser
        UI[React + TypeScript + MUI]
    end
    subgraph API[ASP.NET Core on .NET 10: modular monolith]
        AUTH[Cookie sign-in, permissions, school filter]
        CALC[Tested calculators: results, mastery, measured change]
        JOBS[AI jobs: BackgroundService]
        ORCH[Central orchestrator: 7 agents]
        VAL[Validator: contract, evidence, language rules]
        PDF[QuestPDF report cards]
    end
    DB[(PostgreSQL: each row belongs to one school)]
    GEMMA[Gemma 4]
    FLASH[Gemini 3 Flash: backup]

    UI -->|/api/v1| AUTH
    AUTH --> CALC
    AUTH --> JOBS
    AUTH --> PDF
    CALC <--> DB
    JOBS <--> DB
    JOBS --> ORCH
    CALC -->|computed evidence, no names| ORCH
    ORCH --> GEMMA
    ORCH -.->|busy or slow| FLASH
    GEMMA --> VAL
    FLASH --> VAL
    VAL -->|Pending, for staff review| DB
```

## The learning loop

```mermaid
flowchart LR
    S[Scores by topic] --> G[Gap found by code]
    G --> A[AI drafts a plan]
    A --> T{Teacher reviews}
    T -->|approve or edit| I[Intervention, baseline frozen]
    T -->|reject| X[Not used]
    I --> R[Reassessment]
    R --> M[Measured change with caveats]
    M --> G
```

## Technology and why
| Choice | Reason |
|---|---|
| .NET 10, ASP.NET Core, EF Core | Long-term support, strong typing, exact `decimal` arithmetic for marks |
| PostgreSQL | Free, reliable, a good fit for related school data |
| React, TypeScript, MUI | Fast to build, accessible components |
| `IChatClient` (Microsoft.Extensions.AI) | The model is a setting, not a rewrite |
| Gemma 4 with Gemini Flash as backup | Free tier for the hackathon; an open model as first choice |
| Database job table + `BackgroundService` | Slow AI calls do not block pages, with no extra server to run |

Each decision is recorded in the [ADRs](../02-architecture/adr/).

## What we measured (24 December 2026)
| | Result |
|---|---|
| Automated tests | 216 unit and 68 integration tests pass; 4 opt-in tests (live AI, performance) are skipped by default |
| AI answer quality | All 17 completed runs were valid; 16 of 17 first replies passed every check |
| **AI availability on the free tier** | **Only 17 of 60 runs got an answer (28%)** |
| Speed, 1,000 fictional students, one laptop, one request at a time | Class results 16 ms, class insights 19 ms, admin learning cards 205 ms (p50) |
| Known vulnerable packages | 0 (.NET and npm) |

Details: [AI evaluation](../03-ai/ai-evaluation.md), [performance](../08-quality/performance.md),
[security](../06-security/security-and-privacy.md).

## Limitations
- The free AI tier was unavailable for most evaluation runs. Real use needs a paid tier or a self-hosted Gemma.
- Only fictional data; no school has used it yet, so we make no claim about better learning.
- Not load-tested with many users at once, and online only as a demo with fictional data.
- Topic insight needs marks entered per topic, which is extra work for teachers.

## What's next
A pilot with one school after a data-protection review; WAEC grading; parent reports in Yoruba,
Hausa and Igbo; production hosting and monitoring.
