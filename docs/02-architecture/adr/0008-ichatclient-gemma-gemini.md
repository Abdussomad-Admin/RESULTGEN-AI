# ADR-0008: Model access through IChatClient, with Gemma on the Gemini API

**Status:** Accepted (verified 22 December 2026, see "Verification")
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
The Teacher Intervention agent (Day 4) needs a language model. The project must run on an 8 GB laptop
(no local model server), stay cheap during the hackathon, and must not lock the code to one provider.

## Options considered
1. **Call a provider's REST API directly**: no dependency, but every agent would carry HTTP, retry and parsing code.
2. **A provider SDK in the agents** (Google.GenAI, OpenAI): convenient, but the agents would depend on that vendor.
3. **Microsoft.Extensions.AI `IChatClient`**: one small interface ("send messages, get a reply, with token usage"),
   implemented by adapters for OpenAI-compatible endpoints, Google, Ollama and others.

## Decision
- Agents in Core depend only on `IChatClient` (package `Microsoft.Extensions.AI.Abstractions`) through
  `IAiModelProvider`, which also says whether AI is configured.
- Infrastructure's `GeminiModelProvider` uses `Microsoft.Extensions.AI.OpenAI` pointed at Google's
  OpenAI-compatible endpoint `https://generativelanguage.googleapis.com/v1beta/openai/`.
- Default model `gemma-4-26b-a4b-it` (mixture of experts, faster); `gemma-4-31b-it` can be set with `AI:Model`.
- The key lives only in user-secrets (`AI:Gemini:ApiKey`). Without it, `IsConfigured` is false, the API answers
  503 "AI is not configured" for AI actions, and everything else works.
- Network retry (superseded in part by ADR-0011: no SDK retry on the primary when a fallback is set): the OpenAI SDK's own `ClientRetryPolicy(maxRetries: 1)` (one retry on transient errors and 429/5xx).
  This replaces the planned `Microsoft.Extensions.Http.Resilience` package, which would have wrapped an HttpClient
  the SDK does not use. The agent runner adds the 30-second overall limit and one "repair" retry for invalid output.
- Structured output: we do not rely on JSON-schema mode. The prompt states the exact JSON shape, our validator
  checks every rule, and invalid output gets one repair attempt. `AI:JsonMode` can switch on
  `response_format: json_object` if the live check shows Gemma supports it on this endpoint.

## Consequences
- Swapping the model (another Gemma size, a Gemini model, or a local Ollama model) is a configuration change.
- Tests use a fake `IChatClient`; no test needs the network except the opt-in live smoke test.
- If the OpenAI-compatible endpoint stops serving Gemma, the fallback is Google's official .NET SDK (`Google.GenAI`)
  behind the same interface; only `GeminiModelProvider` changes.

## Verification (22 December 2026, with the owner's key)
- **Model list:** `GET /v1beta/openai/models` and the native `/v1beta/models` both list `models/gemma-4-26b-a4b-it`
  and `models/gemma-4-31b-it`. The configured id `gemma-4-26b-a4b-it` is the right one.
- **Gemma availability:** over about 40 minutes, 14 calls to Gemma (both sizes, both endpoints) almost all returned
  HTTP 503 "This model is currently experiencing high demand", or took longer than 30 s. Two small test prompts did
  get through: `gemma-4-26b-a4b-it` in 2.8 s and `gemma-4-31b-it` (native endpoint) in 31 s. The full intervention
  prompt never completed on Gemma. The code handled every failure as designed: logged as `Error` (HTTP 503) or
  `Timeout`, nothing saved, a clear message in the UI.
- **Thinking output:** Gemma 4 can put its reasoning in the reply (a `<thought>…</thought>` block, or a part marked
  `thought` on the native API). The validator now removes thinking blocks and text around the JSON before checking it
  (3 new unit tests).
- **End-to-end check on a Gemini model:** the same code with `AI:Model=gemini-3-flash-preview` (same key, same
  endpoint, no code change) passed the live smoke test on eval case 01: status Succeeded, 1 attempt,
  **13,148 ms, 873 input tokens, 559 output tokens**, a valid plan citing the right students and numbers. In the
  browser, teacher1 got a Pending plan for JSS 2A Mathematics in about 25 s, edited the summary, approved it (status
  Edited, reviewer recorded) and the dashboard "Pending AI reviews" count went to 0.
- `gemini-2.5-flash` is no longer offered to new keys (HTTP 404).
- **JSON mode:** not tested (Gemma was unavailable); `AI:JsonMode` stays false.
- **Decision:** keep Gemma 4 26B as the primary model (the plan's choice), with `gemini-3-flash-preview` as an
  automatic fallback when Gemma is busy or slow (ADR-0011, added the same day). The live test is now opt-in
  (`RUN_LIVE_AI_TESTS=1`), so the normal test run does not call Google.
