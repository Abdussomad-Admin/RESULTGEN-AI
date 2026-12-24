# Day 6 Plan: Reliability, Evaluation, Security Checks and Submission Materials

**Status:** Approved by Abdulqayyum ("just fix everything"), 23 December 2026
**Deadline:** ForgeHacks, Sunday 27 December 2026, 12:00 PM ET (6:00 PM WAT). Target: submit by 12:00 noon WAT.

## 1. Goal
Turn a working MVP into a **trustworthy, demo-ready** submission. No big new features: fix the known weak spots, measure real quality, and produce the materials judges will see.

## 2. Fix: AI requests no longer time out in the page (background jobs)
**Problem:** when Gemma is busy, a request can take 45+ seconds and the web request times out.
**Fix (no new infrastructure):** "Suggest interventions" and "Draft parent report" create an **AI job** row and return immediately (HTTP 202). A built-in ASP.NET Core `BackgroundService` picks up queued jobs from the database, runs the existing orchestrator with a longer budget (Gemma 30 s, then Flash 60 s), and saves the result. The page shows "Generating..." and checks every 3 seconds. Jobs survive an API restart because they live in the database. Tenant and user are stored with the job and re-applied when it runs. This is the "database table + BackgroundService" approach from the discovery report, so Hangfire and RabbitMQ are still not needed. ADR-0013.

**Small fix:** "Create interventions" asks for the start date (default: today, or the end of the term if the term is over), so baselines are taken at the right point in time.

## 3. AI evaluation (honest numbers for the presentation)
- **12 evaluation cases** (fictional): normal classes, a single-assessment "limited evidence" case, a no-topic-data subject, a high-performing class with no gaps, a class where everyone is weak, and edge cases for the parent report.
- **Automatic checks per output:** schema valid, only known topics and students (hallucination check), cites evidence, no banned or comparison language, no names leaked, within length limits.
- **Measured:** pass rate per check, latency (p50/p95), tokens, which model answered, and run-to-run consistency (3 runs per case).
- **Manual rubric** (you score 5 outputs for usefulness, 1 to 5), because usefulness can't be checked automatically.
- Results go in `docs/03-ai/ai-evaluation.md` with the raw numbers. Whatever the results are, they're reported as they are.

## 4. Security and quality checks
- Re-run every tenant-isolation test, plus a new test sweep that calls **every** `/api/v1` endpoint as a School B user with School A ids and expects 404 or 403 (this catches endpoints we forgot).
- Security headers (CSP, X-Content-Type-Options, Referrer-Policy) and a check for secrets in the repo.
- `dotnet list package --vulnerable` and `npm audit`, with findings fixed or documented.
- A simple performance measurement on seeded data: a 1,000-student school, timing the results calculation and the insights pages. These are real numbers with the hardware stated. We still make no claims about 10,000 users.
- `docs/06-security/security-and-privacy.md`, covering what's done, what isn't, and the NDPA steps needed before any real school.

## 5. Submission materials
- `docs/10-presentation/hackathon-presentation.md`: the problem, solution, architecture diagram (Mermaid), agent flow, technology choices, measured results, limitations and what's next.
- `docs/10-presentation/technical-defence-qa.md`: 15 hard judge questions with honest answers.
- `docs/10-presentation/hackathon-work-log.md`: what was built each day, with commit references.
- A **demo script** (3 minutes) and a **Devpost draft** for you to paste and edit.
- README refresh: screenshots, how to run it, the architecture overview, and an AI-use disclosure.
- **You record the demo video** (I'll give you the script and checklist). It's your voice and your submission.

## 6. Day 7 (Sunday 27 December) buffer
Only fixes, final checks and submission. Submit by noon WAT.
