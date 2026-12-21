# Day 4 Plan: Learning Analytics, AI Foundation and the Teacher Intervention Agent

**Status:** Approved by Abdulqayyum, 21 December 2026
**Requirements covered:** FR-5.1 to FR-5.4, FR-6.1, FR-6.3 to FR-6.6, NFR-4, NFR-6

## 1. Goal
By the end of Day 4, a teacher opens JSS 2A Mathematics and sees **which topics the class and each student struggle with, with the evidence**. They click "Suggest interventions", and the AI agent proposes a plan *based only on that evidence*. The plan arrives as a **pending recommendation**, which the teacher approves, edits or rejects.

## 2. Part A: Learning Analytics engine (deterministic, no AI)
A pure C# class in Core, fully unit-tested, the same way as the results calculator.
- **Topic mastery** (per student, per topic) = marks earned / marks available across every topic section the student sat (term CA, Exam and Diagnostic assessments). Absences don't count as 0, they're left out. Each mastery figure comes with its **evidence**: which assessments and sections, each score/max and date.
- **Gap** = mastery below the school's threshold (default **50%**, configurable). It's marked **"limited evidence"** when it rests on a single assessment.
- **Strength** = mastery of 70% or more.
- **Class view:** average mastery per topic, number of students below the threshold, and the weakest topics first.
- **No topic data, no claim (FR-5.4):** if a subject's scores have no topic sections, the engine returns "not enough data" and never guesses from the subject total.
Screens: **Class insights**, a students-by-topics heatmap (colour plus the number, so it doesn't rely on colour alone), weakest topics, and "students needing support" per topic. Also a **Student insight** page with topic bars and an evidence drawer. Teachers see only their assigned classes, and admins see the whole school.

## 3. Part B: AI foundation
**Mentoring note: what is `IChatClient`?** Microsoft.Extensions.AI defines one small interface for "send messages to a language model, get a reply". Each provider (Google, OpenAI, a local model) ships an implementation. Our agents depend only on the interface, so we can swap the model by changing configuration, not code.
- **Model:** Gemma 4 through the Gemini API. The default is `gemma-4-26b-a4b-it` (mixture of experts, faster), with `gemma-4-31b-it` as an option. Connection: Google's OpenAI-compatible endpoint, if it serves Gemma, otherwise Google's official .NET SDK. Test which works and record the choice in an ADR.
- **API key** lives in user-secrets (`AI:Gemini:ApiKey`), never in git. Without a key, the app says "AI is not configured" and everything else still works.
- **Privacy:** the model receives **only pseudonyms** ("S-104"), topic names and numbers. Never names, the school name or dates of birth. Pseudonyms are turned back into names only in our own UI. Only fictional data during the hackathon.
- **Prompt versioning:** each agent's instructions are a versioned file (e.g. `teacher-intervention.v1.md`), and the version is stored with every AI result.
- **Reliability:** 30-second timeout. One retry on a temporary network error. One "repair" retry if the reply isn't valid JSON (send the validation error back). Then fail with a clear message. Rate limit per school (e.g. 20 AI requests a minute).
- **Logging (`AIExecution` table):** agent, prompt version, model, input and output token counts, latency, status (Succeeded, InvalidOutput, Timeout, Error), who requested it and when.
- **Orchestrator (typed C#, not an LLM):** 1) compute evidence, 2) stop if the evidence isn't enough, 3) pseudonymise, 4) call the agent, 5) validate, 6) save as Pending, 7) log. Calls run inside the request for the MVP (30-second cap); background jobs later (ADR).

## 4. Part C: Teacher Intervention agent
**Input contract (strongly typed C# record):** class, subject, term, threshold, topics with average mastery, and for each weak topic, the students below the threshold (pseudonym, mastery, evidence count).
**Output contract (JSON, validated):**
summary: string (max 600 chars)
interventions: 1 to 5 items, each with title, targetTopic (must be one of the input topics), targetStudents (pseudonyms; must all come from the input), grouping: whole-class | small-group | individual, activities: 1 to 5 short strings, durationWeeks: 1 to 6, howToReassess: string, rationale: string (must cite the evidence), confidence: low | medium | high
limitations: string (what the evidence can't tell us)
**Validation rejects:** invalid JSON, unknown topics or students, missing rationale, and **banned phrases** that label children (e.g. "lazy", "slow learner", "not intelligent", "weak student"). Rejected output is logged and never saved as a recommendation.
**Review (FR-6.4):** an `AIRecommendation` table holds status (Pending, Approved, Edited, Rejected), original output, edited version, reviewer, note, and a snapshot of the evidence used. Screens: dashboard **"Pending AI reviews"** panel, and a review page with evidence on one side, the editable plan on the other, Approve or Reject. Every decision audit-logged.

## 5. Tests
- Unit: mastery maths, absences excluded, gap thresholds, limited evidence, "not enough data", class ranking of topics; contract validation (valid, invalid JSON, unknown student, banned phrase, too many items); pseudonymisation (no real name ever appears in a prompt).
- Orchestrator with a **fake AI client**: success saves Pending; a timeout logs Timeout and saves nothing; bad JSON is repaired once and then fails.
- Integration: teacher scope (unassigned class 403), tenant isolation of insights and recommendations, parent 403.
- One **live smoke test** against the real model (only runs when a key is set), plus 5 saved evaluation cases for Day 6.

## 6. New packages
`Microsoft.Extensions.AI` (+ OpenAI adapter or Google's SDK), `Microsoft.Extensions.Http.Resilience`.

## 7. Docs
ADR-0008 model access via IChatClient and Gemma on the Gemini API. ADR-0009 AI output is a pending recommendation needing human review. ADR-0010 synchronous AI calls for the MVP. Learning notes 09 analytics vs AI, 10 IChatClient and structured output, 11 prompt versioning and output validation. docs/03-ai/multi-agent-architecture.md and agent-contracts.md (first real versions).
