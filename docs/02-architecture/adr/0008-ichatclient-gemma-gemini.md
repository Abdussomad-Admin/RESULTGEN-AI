# ADR-0008: Model access through IChatClient, with Gemma on the Gemini API

**Status:** Accepted (live connection check: see "Verification" below)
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
- Network retry: the OpenAI SDK's own `ClientRetryPolicy(maxRetries: 1)` (one retry on transient errors and 429/5xx).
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

## Verification
To be filled in from the live smoke test once the API key is set: the model ids the endpoint lists, which id was
used, latency and token counts.
