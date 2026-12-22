# Day 5 Plan: Model Fallback, Parent Insight Agent, Intervention Tracking and Dashboards

**Status:** Approved by Abdulqayyum, 22 December 2026
**Requirements covered:** FR-6.2, FR-7.1 to FR-7.3, FR-8.1, FR-8.2 (FR-8.3 if time allows)

## 1. Goal
By the end of Day 5, the full loop from the vision works end to end: **assessment → diagnosis → recommendation → intervention → reassessment → evaluation**. Parents get a clear, respectful report once a teacher approves it, and the AI keeps working even when Gemma is overloaded.

## 2. Reliability fixes first
> **DONE** before Day 5 started: commit 84d8706, ADR-0011.

- **Model fallback**: try Gemma 4 first; on "high demand" (503) or a timeout, retry once on the fallback model (`gemini-3-flash-preview`). Each AIExecution row records *which* model actually answered, and the review screen shows it. Configured in appsettings, not code.
- **The live AI test becomes opt-in** (it runs only when `RUN_LIVE_AI_TESTS=1`), so the normal test suite never fails because Google is busy. Tests should not depend on the internet.

## 3. Parent Insight agent (FR-6.2)
**Input (typed record):** "your child" (no name, no pseudonym needed in the text), class level, term, **published** subject grades and average (no class position, which avoids comparison with classmates), topic strengths and gaps with evidence, and any approved intervention for this child (topic and what's being done).

**Output (JSON, validated):**
headline: one encouraging, honest sentence
strengths: 1 to 4 items { subject, topic?, explanation }
areasToImprove: 0 to 3 items { subject, topic, explanation, evidence }  (topics must come from the input)
homeSupport: 1 to 5 low-cost activities a parent can do without special materials or paid tutoring
schoolSupport: what the school is doing (only if an approved intervention exists)
limitations: what these results can't tell us

**Language rules, enforced by code where possible:** simple English (short sentences, no jargon such as "mastery" or "percentile"). Never compare the child with classmates, never predict their future, never label them (the banned-phrase list from Day 4, plus "below average", "failing" and "behind the class"). Topics and subjects must come from the input. Yoruba, Hausa and Igbo versions are a post-hackathon idea, noted in the roadmap.

**Flow:** a teacher clicks "Draft parent report" on a student's insight page, then the Pending report goes through the same review screen (approve, edit, reject), and only then does the parent see it on "My children". It's only allowed when that term's results are published. The child's first name is inserted by our UI, never sent to the AI.

## 4. Intervention tracking (FR-7)
**Tables:** `Intervention` (SchoolId, class, subject, topic, term, title, description, start and end dates, status Planned, Active or Completed, source recommendation, created by) and `InterventionStudent` (InterventionId, StudentId, **baseline mastery and evidence count, frozen at the start**).

**Creating one:** one click turns an approved recommendation's items into interventions (with their target students), or a teacher creates one manually.

**Reassessment:** "Record reassessment" creates a **Diagnostic** assessment for the topic (the Day 3 kind that never affects term results). Scores are entered in the usual grid.

**Outcome (deterministic, no AI):** for each student, baseline mastery vs mastery from diagnostic assessments dated after the start, as a change in percentage points. For the group: average and median change, and how many students improved, stayed the same (within ±5 points) or declined, plus how many have no reassessment yet.

**Honest caveats, always shown:** sample size; no comparison group, so we can't say the intervention *caused* the change; tests may differ in difficulty; very low starting scores tend to rise on their own ("regression to the mean"). The wording is "measured change", never "the intervention worked".

## 5. Dashboards
- **Teacher:** weakest topics in my classes, active interventions with their latest measured change, pending AI reviews.
- **Parent:** a card per child with the latest published average, the approved parent report, and active support.
- **Admin (if time allows):** school-wide weakest topics by subject.

## 6. Demo seed
One fictional JSS 2A Algebra intervention, started after the First Term exam, with a diagnostic reassessment showing a **realistic, mixed** result: most students improve, one stays the same and one declines. That makes the caveats meaningful in the demo. It's clearly marked as fictional.

## 7. Tests
- Unit: outcome maths (frozen baseline, no reassessment yet, average and median, the ±5 band), parent contract validation (unknown topic, comparison phrases, banned words, too many items), fallback selection logic.
- Integration (fake AI): fallback is used on 503 and the fallback model is recorded; parents see only approved reports for their own children (pending gets 404, another family gets 404); a parent report draft for unpublished results is refused; creating interventions from a recommendation; tenant isolation.

## 8. Docs
ADR-0011 model fallback (DONE, 84d8706). ADR-0012 intervention outcomes are measured change, not proof of cause. Learning notes 12 (baselines, regression to the mean, and why we don't claim cause) and 13 (writing AI output for parents). Update agent-contracts.md and the ER diagram.
