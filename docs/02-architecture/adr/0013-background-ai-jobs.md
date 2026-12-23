# ADR-0013: Run AI requests as background jobs (database table + BackgroundService)

**Status:** Accepted
**Date:** 2026-12-23
**Deciders:** Abdulqayyum (approved the Day 6 plan, "just fix everything"), implemented by Claude
**Supersedes:** ADR-0010 for the web pages (the synchronous endpoints remain for API clients and tests)

## Context
On 23 December, with Gemma busy and Gemini 3 Flash slow, "Suggest interventions" for JSS 2B timed out three
times in a row: the page waited on one HTTP request, and the 20 s + 25 s budget (ADR-0011) was not enough. A
longer budget inside a web request would leave the browser hanging for a minute or more, and the work would be
lost if the API restarted.

## Options considered
1. **Raise the time limits on the synchronous request.** Simple, but a 90-second request is fragile and a bad
   experience.
2. **Hangfire or a message broker (RabbitMQ).** Proven, but new infrastructure and dashboards to run on an 8 GB PC,
   for a handful of AI calls a minute.
3. **A database table plus ASP.NET Core's built-in `BackgroundService`.** No new infrastructure; jobs survive a
   restart; enough for one API instance.

## Decision
Option 3, as the discovery report suggested.
- `POST /api/v1/ai/jobs/interventions` and `POST /api/v1/ai/jobs/parent-reports` run **every check first**
  (permission, teacher scope, enough data, results published, AI configured, rate limit), so errors such as 403,
  409, 429 and 503 come back at once. Then they save an `AiJob` row (status Queued) and return **202 Accepted**.
- `AiJobWorker` (a `BackgroundService`) is woken by an in-memory signal when a job is queued, and otherwise checks
  the table every 5 seconds. It claims the oldest Queued job with a conditional update (Queued → Running), so two
  workers can never run the same job.
- Each job runs in its own DI scope. The worker sets the tenant context to the job's **school, user and role**, then
  calls the same orchestrator code as before (`InterventionService` / `ParentReportService`, mode Background). So
  tenant filters, teacher scope and audit logs behave exactly as in a request, and the checks run again in case
  data changed.
- Background calls get a longer budget: `AI:JobTimeoutSeconds` (default 30) for the primary model and
  `AI:JobFallbackTimeoutSeconds` (default 60) for the fallback.
- The page polls `GET /api/v1/ai/jobs/{id}` every 3 seconds and shows "Generating...". Only the person who queued a
  job can read it (404 for anyone else, even an admin of the same school).
- A job stuck in Running for 3 minutes (the API stopped mid-call) is queued again, at most twice in all, then marked
  Failed with "The request was interrupted".
- A failed job stores a short message that is safe to show (the same text the synchronous endpoint would return)
  and the HTTP status it stands for. Every model call is still logged in `AIExecutions`.

## Consequences
- The page no longer times out, and a slow model gets up to 90 seconds.
- One API instance runs one job at a time. Several API instances would also be safe (the claim is atomic), but
  throughput would need a proper queue; that is a post-hackathon concern.
- Old finished jobs stay in the table; a clean-up job can be added later.
