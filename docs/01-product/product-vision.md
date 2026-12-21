# Product Vision

**Status:** Approved 21 December 2026 (Phase 1)

## One line
**ResultGen AI: from results to understanding.** It turns school results into evidence-based
guidance that helps teachers and parents improve each student's learning, and it checks whether that help worked.

## The problem
Nigerian schools spend a lot of effort producing results (CA + exam scores, grades, positions,
report cards), but a report card only says *how much* a student scored, not *what* they don't
understand. A student with 65% in Mathematics may be strong in Geometry and failing Algebra. Teachers
with large classes rarely have time to do that analysis by hand, parents get numbers they can't act on,
and nobody systematically checks whether extra lessons actually helped.

## The solution
1. **Reliable results management.** Score entry and import, configurable grading, correct totals and positions, PDF report cards. All of it is calculated by tested code, never by AI.
2. **Topic-level learning gaps.** Assessments record scores per topic, so the system can show
   evidence like "Algebra 35% across 2 assessments".
3. **AI-assisted recommendations.** Specialised AI agents turn computed evidence into teacher
   interventions and parent-friendly reports. A teacher reviews everything before it is used.
4. **Intervention tracking.** Record what was done, reassess, and report the measured change honestly, without claiming the intervention caused it.

## Target users
| User | Main need |
|---|---|
| School administrator | Set up the school, publish correct results, see school-wide weak areas |
| Teacher | Enter or import scores, see which students and topics need help, get practical suggestions |
| Parent | Understand their child's strengths, gaps and how to help at home |
| Student (after MVP) | See their own progress and learning path |

## Principles
- **Numbers come from code, words come from AI.** The AI never invents scores, grades or statistics.
- **Evidence first.** Every insight shows the data behind it.
- **Teachers stay in control.** AI output is a draft until a teacher approves it.
- **Respect children.** No labels about intelligence, ability or future. Supportive language only.
- **Privacy by design.** School data is isolated per school, and personal data sent to AI is kept to a minimum.
- **Honesty.** No claims about scale, accuracy or impact that we have not measured.

## What success looks like at ForgeHacks (27 December 2026)
A live demo in which a teacher imports scores for a class and generates report cards, sees which
topics each student is struggling with and why, approves an AI intervention plan, releases a parent
report, enters a reassessment, and sees the measured before/after change, all with each school's data isolated.
