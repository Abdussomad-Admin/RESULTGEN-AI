# Agent responsibilities and contracts

**Status:** Day 4, 21 December 2026. One agent is built. Its contract is enforced in code
(`src/ResultGen.Core/Ai/TeacherInterventionContract.cs`) and pinned by unit tests.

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
