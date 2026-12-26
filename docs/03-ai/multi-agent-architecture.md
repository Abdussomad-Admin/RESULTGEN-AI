# Multi-agent architecture

**Status:** 26 December 2026. Describes what is built: a central orchestrator and seven agents that share `AgentRunner`,
the model fallback, validation and `AIExecution` logging. Intervention tracking uses no AI at all.

## The class term review ([ADR-0015](../02-architecture/adr/0015-central-ai-orchestrator.md))

```mermaid
flowchart LR
    A[Assessment Intelligence] --> P[Performance Analysis]
    A --> G[Learning Gap Detection]
    P --> T[Teacher Intervention]
    G --> T
    P --> L[Learning Path]
    G --> L
    T --> M[Progress Monitoring]
    L --> M
    T -. draft .-> R{Teacher review}
    L -. draft .-> R
```

| Agent | Computed by code | Written by the model | Result |
|---|---|---|---|
| Assessment Intelligence | sections without a topic, thin topics | a topic suggestion per untagged section (no call when all are tagged) | teacher accepts each topic |
| Performance Analysis | averages, medians, ranges, below-threshold counts | what stands out | shown in the run |
| Learning Gap Detection | gaps, whole class / group / individual, evidence strength | the evidence in words | shown in the run |
| Teacher Intervention | topic mastery per pseudonym | a support plan | Pending plan |
| Learning Path | topics, weeks, difficulty, dates | activities, practice questions, targets | Pending path |
| Progress Monitoring | change since the baseline, caveats | the measured change, never a cause | shown in the run |
| Parent Insight (own workflow) | published totals, strengths, gaps | a plain-language report | Pending report |

Only the computed records pass from step to step. No agent reads another agent's text. If the model is busy, the figures
are kept and the step is marked `Partial`. Steps have their own time limit, and one failure does not stop unrelated steps.

## Principle: numbers in code, words from the model
Every number a teacher sees (mastery, averages, gaps, positions) is computed by deterministic, unit-tested C#
(`MasteryCalculator`, `ResultCalculator`). The model never calculates and never decides. It only turns computed
evidence into suggested wording and plans, which a person reviews (ADR-0009).

## The flow for "Suggest interventions"

```mermaid
sequenceDiagram
    actor T as Teacher
    participant UI as Web (Learning insights)
    participant API as AiController
    participant O as InterventionService (orchestrator)
    participant M as MasteryCalculator
    participant R as AgentRunner
    participant LLM as Gemma via IChatClient
    participant DB as PostgreSQL

    T->>UI: Suggest interventions (class, subject, term)
    UI->>API: POST /api/v1/ai/interventions
    API->>O: SuggestAsync
    O->>O: permission + teacher assignment check
    O->>DB: scores, sections, topics, roster
    O->>M: Calculate (pure)
    M-->>O: mastery, gaps, evidence
    O->>O: stop if not enough data or no gaps (409)
    O->>O: pseudonymise: names -> S-104 codes
    O->>O: AI configured? rate limit? (503 / 429)
    O->>R: prompt v1 + evidence JSON
    R->>LLM: system + user messages (20 s; fallback model 25 s if busy)
    LLM-->>R: JSON plan
    R->>R: validate; one repair attempt if invalid
    R-->>O: plan or failure + tokens + latency
    O->>DB: AIExecution (always)
    O->>DB: AIRecommendation (Pending) + audit log (only if valid)
    O-->>UI: recommendation with names resolved for our UI
    T->>UI: approve / edit and approve / reject
```

## The full loop (Day 5)

```mermaid
flowchart LR
    A[Scores and topics] --> B[MasteryCalculator: gaps]
    B --> C[Teacher Intervention agent]
    C --> D{Teacher review}
    D -- approve --> E[Create interventions: baseline frozen]
    E --> F[Reassessment: diagnostic, not in results]
    F --> G[InterventionOutcomeCalculator: measured change + caveats]
    B --> H[Parent Insight agent: published results only]
    E -. what the school is doing .-> H
    H --> I{Teacher review}
    I -- approve --> J[Parent: My children]
```

- Numbers on the right of each arrow come from code; the agents only write words.
- `InterventionService` (teacher) and `ParentReportService` (parent) can be called directly or as orchestrator steps.
- `InterventionTrackingService` and `InterventionOutcomeCalculator` are plain code (ADR-0012): no model judges
  whether support worked.
- Agents do not call each other. The parent agent is told *that* the school gives support, as one line of text
  from an approved intervention, never the teacher agent's raw output.

## Background jobs (Day 6, ADR-0013)
The web pages queue AI requests instead of waiting: `POST /api/v1/ai/jobs/...` checks everything, saves an
`AiJob` and returns 202; `AiJobWorker` runs it with the job's school, user and role and the longer budget
(30 s primary, 60 s fallback); the page polls `GET /api/v1/ai/jobs/{id}` every 3 seconds.

## Components
| Component | Project | Role |
|---|---|---|
| `MasteryCalculator` | Core/Insights | Pure analytics: mastery, gaps, limited evidence, class view |
| `InsightsService` | Core/Insights | Loads data, checks scope, serves the insight screens |
| `WorkflowEngine` | Core/Ai/Orchestration | Order, parallel steps, time limits, skipping; knows nothing about AI |
| `OrchestrationService` | Core/Ai/Orchestration | The three workflows, saved runs and steps, accepting a topic suggestion |
| `ClassReviewAgents` | Core/Ai/Orchestration | Evidence and calls for the four analysis agents |
| `LearningPathPlanner`, `LearningPathService` | Core/Ai | Plans the weeks in code; drafts, review and the parent view |
| `AgentText` | Core/Ai | Shared rules: banned phrases, causal phrases, only numbers from the evidence |
| `InterventionService` | Core/Ai | Service for the Teacher Intervention agent, and the review actions |
| `InterventionEvidence` | Core/Ai | Builds the agent input with pseudonyms only |
| `InterventionPlanValidator` | Core/Ai | Output contract checks, banned phrases |
| `AgentRunner` | Core/Ai | One call, time limit, repair retry, token counts; never throws for model problems |
| `AiRateLimiter` | Core/Ai | 20 requests a minute per school (in memory) |
| `PromptLibrary` | Core/Ai | Versioned prompts embedded from `Ai/Prompts/*.md` |
| `GeminiModelProvider` | Infrastructure/Ai | `IChatClient` for Gemma on the Gemini API, plus the fallback model (ADR-0008, 0011) |
| `ParentReportService` | Core/Ai | Service for the Parent Insight agent: published results only, review, parent view |
| `ParentReportValidator` | Core/Ai | Parent output contract: no labels, comparisons, predictions, jargon or paid help |
| `InterventionTrackingService` | Core/Interventions | Interventions from approved plans, frozen baselines, reassessments |
| `InterventionOutcomeCalculator` | Core/Interventions | Pure: measured change, median, categories, caveats (ADR-0012) |
| `LearningDashboardService` | Core/Dashboard | Weakest topics, active interventions, pending reviews |

## Privacy (FR-6.6)
**Analysis agents and Learning Path:** the class name or level, subject, term, topic names and computed figures. Students
are codes ("S-104"), and a learning path says only "JSS 2". Assessment titles are sent because topics are often named there;
a student's name inside a title is replaced first. An integration test runs a whole class review and checks every prompt.

**Parent Insight agent:** the model receives "JSS 2", the term, published totals and grades, the average, topic
percentages and one line about school support. No name, pseudonym, admission number, school or class letter; an
integration test checks the captured prompt for all of them. The child's first name is added only in our UI.

**Teacher Intervention agent:** the model receives the class name (e.g. "JSS 2A"), subject, term label, the threshold, topic names, mastery numbers
and student pseudonyms ("S-104"). Never names, admission numbers, ids, the school name or dates of birth. An
integration test sends a real request through the API and checks the captured prompt for every name and admission
number in the class. Pseudonyms are resolved back to names only in ResultGen's own review screen. During the
hackathon only fictional data is used.

## Logging (NFR-6)
`AIExecution` records agent, prompt version, model, input and output tokens, latency, attempts, status
(Succeeded, InvalidOutput, Timeout, Error) and a short error, for every call. It never stores the prompt text.

## Failure behaviour
| Situation | Result |
|---|---|
| No topic sections / no scores | 409, "not enough data"; no AI call |
| No student below the threshold | 409, nothing to suggest; no AI call |
| No API key | 503 "AI is not configured"; insights still work |
| More than 20 requests in a minute | 429 |
| Primary busy (5xx/429) or slow (20 s) | Same request once to the fallback model (25 s); the plan records which model answered (ADR-0011) |
| Primary and fallback both fail | 502 "AI service is busy", logged with both errors, nothing saved |
| Timeout with no fallback | 502, logged as Timeout, nothing saved |
| Invalid output twice | 502, logged as InvalidOutput, nothing saved |
| Provider error | 502, logged as Error (type and HTTP status only) |
