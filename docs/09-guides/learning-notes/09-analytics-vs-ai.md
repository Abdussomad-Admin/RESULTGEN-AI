# Learning note 09: analytics versus AI, and why ResultGen keeps them apart

## Two very different tools
| | Analytics (deterministic code) | AI (language model) |
|---|---|---|
| Same input gives | always the same output | possibly a different output each time |
| Good at | counting, averaging, ranking, thresholds | wording, suggestions, summarising |
| Can be unit-tested | exactly (`Assert.Equal(24.0m, ...)`) | only by checking rules and samples |
| Explains itself | yes: the formula and the evidence | not reliably |
| Cost per call | nothing | tokens (money), latency (seconds) |

## ResultGen's rule: numbers in code, words from the model
`MasteryCalculator` computes every mastery figure: marks earned / marks available over each topic section a student
sat, across CA, Exam and diagnostic checks. Absences are left out (a missing score is not 0). A figure is a
**gap** below the school threshold (default 50%), a **strength** at 70% or more, and **limited evidence** when it
rests on one assessment. No topic sections means "not enough data": a subject total is never used to guess topics
(FR-5.4).

Only then does the AI get involved, and only with that computed evidence. It suggests what to do about a gap; it
never decides whether there is one.

## Why not let the model read the scores?
- It could miscalculate (models are not calculators), and nobody would notice.
- Results must be reproducible for parents and inspectors.
- Sending raw score sheets would send far more personal data than needed.
- Computing first means we can stop early: no gaps, no AI call, no cost.

## Evidence travels with every number
Each `TopicMastery` carries its evidence list (assessment, score/max, date). The Student insight drawer shows it,
and the AI review page shows the same evidence the model saw. A teacher can always ask "why does it say 24%?" and get
an answer: "2.5 of 10 in the CA and 3.5 of 15 in the exam".
