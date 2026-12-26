# Agent responsibilities and contracts

**Status:** 26 December 2026. Seven agents are built. Their contracts are enforced in code
(`TeacherInterventionContract.cs`, `ParentInsightContract.cs`, `AnalysisContracts.cs`, `LearningPathContract.cs` in
`src/ResultGen.Core/Ai`) and pinned by unit tests.

## Rules for the five newer agents
All five reject invalid JSON, empty or over-long fields, topics that are not in the input, labels for children, predictions,
and **any number that is not in the evidence** (a number may be quoted exactly or rounded to a whole number).

| Agent (prompt version) | Output | Extra rules |
|---|---|---|
| `performance-analysis.v1` | `summary`, `points[]` (`topic`, `observation`, `evidence`, `nextStep`), `limitations` | `evidence` must contain a number |
| `learning-gap-detection.v1` | same as above | same; topics must be detected gaps |
| `progress-monitoring.v1` | same as above | never claims a cause ("because of", "led to", "worked"...) |
| `assessment-intelligence.v2` | `summary`, `suggestions[]` (`section`, `topic`, `reason`), `limitations` | only untagged sections or questions, only this subject's topics; no suggestion is a valid answer |
| `learning-path.v1` | `summary`, `weeks[]` (`week`, `topic`, `difficulty`, `objective`, `activities`, `practiceQuestions`, `resources`, `target`), `limitations` | must follow the weeks, topics and difficulty that code planned; no web links, paid help or comparison |

**Live check (26 Dec 2026):** two class reviews of JSS 2B Basic Science (fictional data) finished in 66 s and 61 s. Gemma was
busy each time, so `gemini-3-flash-preview` answered all four calls. The first run showed raw field names ("averagePercent"),
so those are now rejected. Assessment Intelligence and Progress Monitoring have not yet been tried with a live model.

Practice questions have no answers, because we cannot verify an answer the model writes. The teacher checks each question
before approving. An edited path goes through the same rules again.

## Teacher Intervention agent (`teacher-intervention`)
**Responsibility:** given computed gap evidence for one class, subject and term, propose 1 to 5 practical
interventions. It does not calculate, diagnose causes or contact anyone.
**Prompt:** `src/ResultGen.Core/Ai/Prompts/teacher-intervention.v1.md` (version `teacher-intervention.v1`, stored with
every result).
**Called by:** `InterventionService.SuggestAsync`, from "Suggest interventions" on the Learning insights page.
**Who may call it:** `ai.generate` (admins: any class; teachers: classes and subjects they teach).

### Input (C# record `TeacherInterventionInput`, sent as JSON)
| Field | Meaning |
|---|---|
| `className`, `subject`, `term` | e.g. "JSS 2A", "Mathematics", "2026/2027 First term" |
| `thresholdPercent` | the school's gap threshold (default 50) |
| `classSize` | number of students in the class |
| `topics[]` | `topic`, `classAverageMastery`, `studentsWithData`, `studentsBelowThreshold` (weakest first) |
| `weakTopics[]` | `topic` and `studentsBelowThreshold[]`: `student` (pseudonym), `mastery`, `assessmentCount`, `limitedEvidence` |

### Output (JSON, validated by `InterventionPlanValidator`)
| Field | Rule |
|---|---|
| `summary` | required, at most 600 characters |
| `interventions` | 1 to 5 items |
| `interventions[].title` | required, at most 120 characters |
| `interventions[].targetTopic` | must be one of the input topics, exactly |
| `interventions[].targetStudents` | pseudonyms from the input only; required for small-group and individual work |
| `interventions[].grouping` | `whole-class`, `small-group` or `individual` |
| `interventions[].activities` | 1 to 5 short strings |
| `interventions[].durationWeeks` | 1 to 6 |
| `interventions[].howToReassess` | required |
| `interventions[].rationale` | required and must cite the evidence (contain a number) |
| `interventions[].confidence` | `low`, `medium` or `high` |
| `limitations` | required: what the evidence cannot tell |

**Rejected:** invalid JSON, unknown topics or students, missing or uncited rationale, out-of-range values, and
phrases that label children: lazy, slow learner(s), not intelligent, unintelligent, weak student(s), dull, stupid,
dumb, hopeless, backward, low IQ, not smart, careless student(s). Matching is whole-word and case-insensitive.

### Reliability
20-second limit on the primary model; if it is busy (5xx/429) or slow, one try on the fallback model (25 s, ADR-0011). One repair attempt that sends the validation errors back.

### Evaluation
Five saved cases in `tests/ResultGen.IntegrationTests/AiEvals/` (small group, whole class, limited evidence,
single student, no labels under pressure) with expectations, for the Day 6 evaluation. The live smoke test runs
case 01 against the real model when a key is set.

## Parent Insight agent (`parent-insight`)
**Responsibility:** turn one child's *published* results for a term into a short, warm report a parent can act on:
what went well, what the child is working on, how to help at home, and what the school is doing. It does not
calculate, compare with other children, predict, or diagnose causes.
**Prompt:** `src/ResultGen.Core/Ai/Prompts/parent-insight.v1.md` (version `parent-insight.v1`).
**Called by:** `ParentReportService.DraftAsync`, from "Draft parent report" on a student's insight page.
**Who may call it:** `ai.generate` (admins: any student; teachers: students in a class they teach). Needs the
class's results for that term to be **published** (409 otherwise). Parents cannot call it.
**Who may read the result:** reviewers (`ai.review`) at once; the child's linked parents only after approval.

### Input (C# record `ParentInsightInput`)
| Field | Meaning |
|---|---|
| `classLevel` | "JSS 2", never the class letter |
| `term` | e.g. "2026/2027 First term" |
| `subjects[]` | `subject`, published `total`, `grade` |
| `average` | the published term average (no position) |
| `strengths[]` | up to 4 topics the child did well in: `subject`, `topic`, `percent`, `assessmentCount` |
| `topicsToWorkOn[]` | up to 3 gap topics, same fields |
| `schoolSupport[]` | `subject`, `topic`, `whatTheSchoolIsDoing`, from Active or Completed interventions that include the child |

**Never sent:** name, pseudonym, admission number, school name, class letter, position, date of birth.
An integration test captures the real prompt and checks for every one of them.

### Output (JSON, validated by `ParentReportValidator`)
| Field | Rule |
|---|---|
| `headline` | required, one sentence |
| `strengths` | 1 to 4: `subject`, optional `topic`, `explanation` |
| `areasToImprove` | 0 to 3: `subject`, `topic` (must be in the input), `explanation`, `evidence` (must contain a number) |
| `homeSupport` | 1 to 5 free, practical tips; no paid help (tutor, lessons, buy...) |
| `schoolSupport` | required when the input has school support, empty when it has none |
| `limitations` | required: what marks cannot show |

**Rejected anywhere in the text:** labels (the Day 4 list plus "below average", "failing", "behind the class"...),
comparisons ("classmates", "compared with", "rest of the class"...), predictions ("will fail", "will never"...),
jargon ("mastery", "percentile", "proficiency", "threshold", "pseudonym", "diagnostic"), any `S-123` code, and
sentences longer than 30 words.

### Reliability and review
Same `AgentRunner` as the teacher agent: 20 s primary, fallback model once if busy or slow (ADR-0011), one repair
attempt. Every call is logged in `AIExecutions` with agent `parent-insight`. A valid report is saved as a
`ParentReport` with status Pending; a teacher approves, edits (re-validated with the same rules) or rejects it
with a note. The child's first name is added only by ResultGen's UI.

### Live check (23 Dec 2026)
`LiveAiSmokeTests.The_real_model_returns_a_valid_parent_report` (opt-in, `RUN_LIVE_AI_TESTS=1`): Gemma busy
(HTTP 503), `gemini-3-flash-preview` answered valid JSON in about 10 s, 769 input / 315 output tokens. Earlier the
same day both models timed out for a few minutes, so the test sometimes fails for reasons outside our code.
