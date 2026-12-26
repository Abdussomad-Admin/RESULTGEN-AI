# AI model strategy

| Use | First | Backup | Why |
|---|---|---|---|
| Plans, reports, reviews, learning paths | `gemma-4-26b-a4b-it` | `gemini-3-flash-preview` | An open model that a school could host itself later ([ADR-0008](../02-architecture/adr/0008-ichatclient-gemma-gemini.md)) |
| Reading a printed sheet | `gemini-3-flash-preview` | `gemma-4-26b-a4b-it` | It read our sample sheet correctly ([ADR-0021](../02-architecture/adr/0021-reading-printed-sheets.md)) |

- **Changing a model is configuration** (`AI:Model`, `AI:FallbackModel`), not code. Agents know only `IChatClient`.
- **Backup rule:** used once, when the first model is busy (HTTP 429 or 5xx) or too slow. A wrong answer is repaired once with the
  same model, not sent to another ([ADR-0011](../02-architecture/adr/0011-ai-model-fallback.md)).
- **Time limits:** 30 s for the usual first model and 60 s for its backup in background jobs.
- **Cost control:** at most 20 model calls a minute for a school and 10 AI requests a minute for a person. Tokens are stored for every call.
- **Without a key** the AI buttons explain that AI is not set up, and everything else works.

## What we know and do not know
On 24 December only 17 of 60 evaluation runs on the free tier got an answer; all 17 were valid ([evaluation](ai-evaluation.md)).
Real use needs paid or self-hosted capacity. Gemma hosted by ourselves has not been tried, and no cost per school has been measured.
