# ADR-0011: Fall back to a second model when the primary is busy

**Status:** Accepted, recommended default pending Abdulqayyum's review (switchable in configuration)
**Date:** 2026-12-22
**Deciders:** Chosen by the project coordinator (Claude) as the default; Abdulqayyum to confirm

## Context
On 22 December, Google's Gemma 4 models answered almost every request with HTTP 503 "This model is currently
experiencing high demand" (ADR-0008, Verification). The same key and endpoint served `gemini-3-flash-preview`
without problems. A teacher clicking "Suggest interventions" should not depend on one model's busy hours.

## Decision
- Two settings in section `AI`: `Model` (primary, default `gemma-4-26b-a4b-it`) and `FallbackModel` (default
  `gemini-3-flash-preview`; an empty string turns the fallback off). Switching either is a configuration change.
- `AgentRunner` sends the request to the primary. If the primary is **busy** (HTTP 5xx or 429) or **too slow**, it
  sends the same request once to the fallback. Invalid output is not a reason to fall back (the model answered;
  the repair retry handles it), and neither are client errors such as 400 or 401.
- Time limits: primary `TimeoutSeconds` (default 20), fallback `FallbackTimeoutSeconds` (default 25), so the worst
  case is about 45 seconds. With a fallback configured, the primary gets no SDK retry, so a busy model is handed
  over at once; without one, the primary keeps its single SDK retry.
- `AIExecution.Model` and `AIRecommendation.Model` record the model that actually answered, and
  `FallbackFromModel` the primary when a fallback happened (migration `AiModelFallback`). Attempts and tokens are
  summed across both models. The review screen shows "answered by <model> (backup: <primary> was busy)".
- If both fail, nothing is saved, the execution is logged with both errors, and the teacher sees "The AI service is
  busy (the main and backup models are unavailable)". With no fallback, the log says "No fallback model is
  configured (AI:FallbackModel)".

## Consequences
- Plans may come from a different model than the primary. That is visible on every plan and in `AIExecutions`,
  and the human review step (ADR-0009) is unchanged.
- The fallback is a Google model on the same key, so the privacy rules are the same: pseudonymised evidence only.
- Costs can differ by model; `AIExecutions` makes it measurable per model.
- Revisit when Gemma's availability is known to be steady, or for production (paid tier, background jobs).

## Verification (22 December 2026)
Opt-in live test (`RUN_LIVE_AI_TESTS=1`), eval case 01: Gemma was busy, the fallback answered:
`answeredBy=gemini-3-flash-preview fallbackFrom=gemma-4-26b-a4b-it status=Succeeded attempts=2
latencyMs=17921 inputTokens=873 outputTokens=660`.
