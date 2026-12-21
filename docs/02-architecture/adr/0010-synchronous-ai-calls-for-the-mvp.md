# ADR-0010: Synchronous AI calls for the MVP

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
"Suggest interventions" calls a hosted model, which can take several seconds. Long work is often moved to a
background queue. The MVP runs on one laptop with no Docker and no message broker.

## Options considered
1. **Background job queue** (Hangfire, Quartz or a hosted service with a database queue): the request returns at
   once and the page polls. More moving parts, more failure modes to test.
2. **Synchronous call inside the HTTP request** with a hard time limit.

## Decision
Option 2 for the MVP: the request waits for the model, with a 30-second overall limit (`AI:TimeoutSeconds`),
one network retry and one repair retry inside it. The page shows a spinner ("Asking the AI…"). A per-school limit of
20 AI requests a minute (in memory) protects cost and quota.

## Consequences
- Simple to build and test; the teacher sees the plan as soon as it exists.
- One API instance holds a request open per AI call; fine for a school, not for thousands of concurrent users.
- The in-memory rate limit is per API instance. When ResultGen runs on more than one instance, or when agents
  run longer (Day 5 report comments for a whole class), move the calls to a background queue with a database-backed
  job table and revisit this ADR.
