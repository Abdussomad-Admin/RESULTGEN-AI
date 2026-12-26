# System architecture

**Status:** describes the code of 26 December 2026.

One ASP.NET Core application (a modular monolith, [ADR-0002](adr/0002-modular-monolith.md)) serves the API and the built web app.
One PostgreSQL database holds every school's data.

```mermaid
flowchart TB
    subgraph Browser
      WEB[React + TypeScript web app]
    end
    subgraph "One container"
      API[ResultGen.Api: routes, sign-in, permissions, errors]
      CORE[ResultGen.Core: rules, calculators, agents, validators]
      INF[ResultGen.Infrastructure: database, Excel, PDF, AI client]
      WORKER[Background worker for AI jobs]
    end
    WEB -->|same-origin cookie| API --> CORE
    WORKER --> CORE
    INF -->|implements Core interfaces| CORE
    INF --> DB[(PostgreSQL)]
    INF --> AI[Google AI: Gemma 4, Gemini Flash]
```

| Project | Holds | May depend on |
|---|---|---|
| `ResultGen.Core` | Entities, services, calculators, agents and their validators | nothing of ours |
| `ResultGen.Infrastructure` | EF Core, migrations, Excel and PDF files, the AI provider, seeding | Core |
| `ResultGen.Api` | Controllers, authentication, tenant middleware, the job worker | Core, Infrastructure |
| `web` | The React app. It shows and collects; it never calculates a result | the API |

## Rules the structure protects
1. **Numbers come from code.** `ResultCalculator`, `MasteryCalculator` and `ProgressLine` are pure functions with unit tests.
2. **AI output is a draft.** It is validated, saved as Pending and decided by a person ([ADR-0009](adr/0009-ai-output-is-a-pending-recommendation.md)).
3. **Schools are separate.** A filter on every school-owned table, a check on every write, and tests that try to cross over
   ([ADR-0003](adr/0003-shared-schema-multi-tenancy.md)).

## Background processing
A single worker inside the API takes AI jobs from a database table, oldest first ([ADR-0013](adr/0013-background-ai-jobs.md)).
Class reviews, plans, reports, learning paths and sheet reading all use it.

**Limits:** one worker, one job at a time, inside one API instance. Before running several instances, the claim of a job and the
in-memory AI rate limit need to become shared.
