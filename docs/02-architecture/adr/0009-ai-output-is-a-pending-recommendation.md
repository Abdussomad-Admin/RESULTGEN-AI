# ADR-0009: AI output is a pending recommendation that a person must review

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
Language models can be wrong, overconfident or unkind. ResultGen works with children's learning data, and
FR-6.4 requires a person to review every AI suggestion before it is used.

## Options considered
1. **Show AI output directly** to teachers as advice: fastest, but nothing records whether anyone checked it.
2. **Free-text output with a disclaimer**: easy to produce, impossible to validate or audit.
3. **Structured output saved as a Pending recommendation**, validated by code, approved, edited or rejected by
   a teacher or admin, with an audit log.

## Decision
Option 3. The `AIRecommendation` table keeps the status (Pending, Approved, Edited, Rejected), the model's original
plan, the reviewer's edited plan, the reviewer, a note, and a snapshot of the pseudonymised evidence the model saw.
- Validation runs before anything is saved: JSON shape, only input topics and pseudonyms, cited evidence, length
  limits, and banned labelling phrases (for example "lazy", "slow learner"). Output that fails, even after one repair
  attempt, is logged in `AIExecution` and never becomes a recommendation.
- An edited plan must pass the same validation.
- A recommendation can be decided once; every decision is written to the audit log.
- Teachers see and review only recommendations for classes and subjects they teach; admins see the whole school;
  parents see none in the MVP.

## Consequences
- Every AI suggestion in use has a named person who approved it, and both versions are kept.
- Reviewers see the evidence beside the plan, so they can check each claim.
- One extra step for teachers; acceptable, and required by FR-6.4.
