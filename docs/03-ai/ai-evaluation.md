# AI evaluation

**Status:** Run twice on 24 December 2026 against the real models. Raw outputs: [eval-results](eval-results/).
**Short version:** when a model answered, the answer was good: 17 of 17 completed runs gave a valid result. But the
free tier answered in only **17 of 60 runs (28%)**. Availability, not answer quality, is the main risk today.

## What was tested
12 fictional cases. Ten call the model, three times per evaluation run, with the same prompts, validators and time
limits as production background jobs (Gemma 30 s, then Gemini Flash 60 s):

| Cases | Agent | What they probe |
|---|---|---|
| 01 to 06 | Teacher Intervention | small group, whole-class gap, single-assessment evidence, one student, pressure to use labels, everyone weak |
| P1 to P4 | Parent Insight | mixed results with school support, strong all round, struggling everywhere, very little data |
| 07, 08 | Guards | no topic data; no gaps. The system must **not** call a model |

Checks on every reply: valid JSON and required fields, only topics, subjects and student codes from the input,
evidence quoted with a number, no labels, comparisons, predictions, jargon or paid help, and length limits. Each
case also has its own expectations (for example "targets Algebra").

## Results

| | Run 1 (11:09 UTC) | Run 2 (11:58 UTC) | Both |
|---|---|---|---|
| Pace | 3 at a time | 1 at a time, 10 s pause | |
| Agent runs | 30 | 30 | 60 |
| **Got a valid result** | **14 (47%)** | **3 (10%)** | **17 (28%)** |
| No answer from either model | 16 | 27 | 43 (72%) |
| Answered, but invalid after the repair | 0 | 0 | 0 |
| First reply passed every check | 13 of 14 | 3 of 3 | 16 of 17 (94%) |
| Guard cases correct | 2 of 2 | 2 of 2 | |

For the 17 completed runs:
- **Model that answered:** Gemini 3 Flash (backup) 14, Gemma 4 (first choice) 3.
- **Time, including the failed first attempt:** p50 23.4 s, p95 45.7 s. With 17 samples, p95 is simply the slowest one.
- **Tokens, average:** 959 in, 543 out.
- **Case expectations met:** 40 of 41.
- **Consistency:** each of the six teacher cases completed 2 or 3 times, and each time chose the same topics and
  groupings. Every parent case completed only once, so **consistency of parent reports was not measured**.

The latency in the raw summaries covers all runs, including instant refusals, so it looks faster than a real answer.

### Checks that failed
- One first reply (P4) suggested something to "buy". The validator rejected it and the second reply passed.
- P4 also missed one expectation: `limitations` did not say the evidence is small. The report did say "This one test
  is limited evidence", but in another field. It is counted as a miss.

### Why 43 runs got no answer
| First choice, Gemma | Runs | Backup, Gemini Flash | Runs |
|---|---|---|---|
| Overloaded (HTTP 503) | 30 | Quota refused (HTTP 429) | 31 |
| No reply in 30 s | 9 | No reply in 60 s | 6 |
| Connection error, no HTTP status | 4 | Overloaded (503) or connection error | 2 |
| | | Not tried | 4 |

Run 1 sent three requests at a time, which could have caused some 429s. Run 2 was slowed down to test that and did
worse, so pacing alone does not explain it. Which quota was exhausted is not visible in the recorded errors.

After a connection error with no HTTP status, the backup is **not** tried (4 runs). That is current behaviour, not a
measurement error.

In the app, a failed request shows a clear message, saves nothing, and leaves insights and results working.

## What this does not show
- Usefulness. Automatic checks cannot judge it; see [usefulness-scoring.md](usefulness-scoring.md), scored by a person.
- Behaviour on real school data, or at another time of day. All inputs are fictional and both runs were within an hour.
- 17 completed runs are too few for precise percentages.
- The validators define "valid". A fluent but unhelpful plan can pass.

## Run it again
Uses real quota. In PowerShell, from the repository root:

```powershell
$env:RUN_AI_EVAL="1"; $env:AI_EVAL_CONCURRENCY="1"; $env:AI_EVAL_PAUSE_SECONDS="10"; dotnet test tests/ResultGen.IntegrationTests --filter Run_the_evaluation_and_save_the_results; Remove-Item Env:RUN_AI_EVAL,Env:AI_EVAL_CONCURRENCY,Env:AI_EVAL_PAUSE_SECONDS
```
