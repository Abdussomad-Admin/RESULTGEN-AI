# ADR-0017: Marks per question, with topic sections calculated from them

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for the feature), implemented by Claude

## Context
Marks per topic section are quick to enter, but one mark for "Algebra" is thin evidence. Marks per question are stronger.
Results, reassessments and older data already use sections, and the term total must never have two answers.

## Options considered
1. **Two separate calculations**, one for sections and one for questions. Every reader of marks needs both paths, and they can disagree.
2. **Replace sections by questions everywhere.** Clean, but teachers who want quick entry lose it, and old data needs converting.
3. **Questions are the source; sections are calculated from them.**

## Decision
Option 3. An assessment may have questions (`AssessmentQuestion`, `QuestionTopicMapping`, `StudentAnswer`).
- The marks of the questions must add up to the assessment's maximum.
- Saving marks also writes one section score per topic, the sum of that topic's questions. If one question has no mark,
  that section score is missing, and the result shows as incomplete. A blank is never read as 0.
- Term results read sections as before, so the total is the sum of the question marks by construction. A test checks it.
- Topic mastery uses question marks when an assessment has them, and topic sections otherwise. An answered question counts
  even when the student left another one blank.
- Confidence describes the amount of evidence, not the student: **Low** for one assessment with fewer than 5 questions on the topic,
  **High** for three assessments, or two with at least 8 questions, and **Medium** between them. These limits are our own
  judgement, not a statistical test.
- One question has at most one topic. The Assessment Intelligence agent may suggest a topic; a person must accept it.

## Consequences
- After marks exist, topics and texts can change but the number of questions and their marks cannot.
- An assessment that already has section scores cannot switch to questions; create a new one.
- A question about two topics must be split or given its main topic.
- Question texts can go to the AI model when a teacher asks for topics. Texts with a name from the class are left out.
