# ADR-0012: Show an intervention's measured change, never claim it caused the change

**Status:** Accepted
**Date:** 2026-12-23
**Deciders:** Abdulqayyum (approved the Day 5 plan on 22 December), implemented by Claude

## Context
Day 5 lets a teacher turn an approved AI plan into interventions and reassess the students afterwards. The obvious
headline, "the intervention raised Algebra scores by 12 points", is not something our data can support:
- there is no comparison group of similar students who did not get the support;
- the reassessment is a different test from the CA and exam behind the baseline, and may be easier or harder;
- students are chosen *because* their scores were low, and very low scores tend to rise on the next test anyway
  (regression to the mean, learning note 12);
- groups are small, so one student can move the average a lot.

A school that reads "the AI intervention worked" might drop support that was needed, or keep support that did
nothing. Judges and teachers should be able to trust every number on the screen.

## Options considered
1. **Report "improvement" as the effect of the intervention.** Simple and attractive, but not true.
2. **Run a proper comparison (randomise who gets support).** The right method for research, but unfair to withhold
   support from struggling children in a school, and far beyond an MVP.
3. **Report the measured change, in code, always with caveats.** Honest and useful: teachers still see who moved.

## Decision
Option 3.
- The baseline is **frozen** when the intervention is created: each student's topic figure from `MasteryCalculator`
  (marks earned / marks available on the topic this term), plus how many assessments it came from. Later scores
  never change it.
- A reassessment is a Diagnostic assessment with one section on the topic. It never counts toward term results.
- `InterventionOutcomeCalculator` (Core, pure, unit-tested) computes change in percentage points per student, the
  median and average change, and counts of Improved / About the same / Declined. "About the same" is within
  ±5 points.
- The words "effect", "impact" and "caused" are not used. The screen says "Measured change" and always shows the
  caveats: no comparison group, different test, regression to the mean (when any baseline is below 30%), small group
  (fewer than 10 reassessed), or "no reassessment yet".
- Students not yet reassessed are counted separately and never treated as zero change.
- The AI never computes or judges outcomes. It may only be told *that* the school is giving support (parent report).

## Consequences
- The numbers are less exciting than "+12 points thanks to AI", but they survive a technical defence.
- A later phase can add a comparison (for example, the same topic for similar students in another class) without
  changing the stored data.
- Teachers can still see individual movement and decide what to do next.
