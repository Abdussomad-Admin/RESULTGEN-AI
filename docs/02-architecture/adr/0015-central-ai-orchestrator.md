# ADR-0015: A central AI orchestrator in plain C#

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for all seven agents), implemented by Claude

## Context
Two agents each had their own service. The full product needs seven, and some depend on the results of others. We need
one place that decides the order, runs independent agents together, limits their time, survives a busy model and shows
staff what happened.

## Options considered
1. **Let a model decide which agent to call next.** Flexible, but the order can change between runs, is hard to test,
   and costs an extra model call per decision.
2. **An agent framework or a workflow server.** Powerful, but a new dependency to learn and host for one workflow with six steps.
3. **A small workflow engine in C#**, with each workflow written as a list of steps and their dependencies.

## Decision
Option 3.
- `WorkflowEngine` starts a step as soon as the steps it waits for have finished, so independent steps run together.
  `Needs` means "I need its evidence, otherwise skip me"; `After` means "only wait for it". Loops are rejected.
- Each step has its own time limit, database context and status: Succeeded, Partial, Skipped or Failed. One failed step
  does not stop the steps that do not need it.
- **Agents exchange computed C# records only.** No agent reads another agent's text, so one agent's mistake cannot
  spread, and text cannot carry instructions from one prompt into the next.
- **Models never calculate.** Code computes the evidence, and a reply is rejected when it contains a number that is not in
  that evidence. If the wording fails, the figures are still saved and shown (`Partial`).
- A run is stored in `OrchestrationRuns` and `OrchestrationSteps` with timing, model, tokens, evidence and output. It runs as a
  background job (ADR-0013): the API answers 202 and the page polls.
- Whatever changes something for a person (support plan, learning path, parent report, topic for a section) stays a
  suggestion until staff accept it (ADR-0009).

## Workflows
| Workflow | Steps |
|---|---|
| `ClassTermReview` | Assessment Intelligence → Performance Analysis + Learning Gap Detection → Teacher Intervention + Learning Path → Progress Monitoring |
| `StudentLearningPath` | Learning Path |
| `ParentUpdate` | Parent Insight |

## Consequences
- The order is fixed, visible and covered by unit tests with fake models.
- A new workflow needs a code change. That is fine while the workflows are few.
- A class review drafts a path for **one** student: the one with the most gaps who has no open path. This keeps the AI
  quota and the teacher's review work reasonable.
- A run interrupted by a restart is closed as failed and not repeated, because its drafts may already be saved.
- One review can make up to six model calls, more with repairs. On the free AI plan some steps may end as Partial or Failed.
