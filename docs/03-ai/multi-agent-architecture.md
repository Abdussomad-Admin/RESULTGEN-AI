# Multi-agent architecture

**Status:** Day 4, 21 December 2026. Describes what is built: one agent (Teacher Intervention) behind a typed
orchestrator. Later agents (report comments, parent summaries) will follow the same pattern.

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

## Components
| Component | Project | Role |
|---|---|---|
| `MasteryCalculator` | Core/Insights | Pure analytics: mastery, gaps, limited evidence, class view |
| `InsightsService` | Core/Insights | Loads data, checks scope, serves the insight screens |
| `InterventionService` | Core/Ai | Orchestrator for the Teacher Intervention agent, and the review actions |
| `InterventionEvidence` | Core/Ai | Builds the agent input with pseudonyms only |
| `InterventionPlanValidator` | Core/Ai | Output contract checks, banned phrases |
| `AgentRunner` | Core/Ai | One call, time limit, repair retry, token counts; never throws for model problems |
| `AiRateLimiter` | Core/Ai | 20 requests a minute per school (in memory) |
| `PromptLibrary` | Core/Ai | Versioned prompts embedded from `Ai/Prompts/*.md` |
| `GeminiModelProvider` | Infrastructure/Ai | `IChatClient` for Gemma on the Gemini API (ADR-0008) |

## Privacy (FR-6.6)
The model receives the class name (e.g. "JSS 2A"), subject, term label, the threshold, topic names, mastery numbers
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
