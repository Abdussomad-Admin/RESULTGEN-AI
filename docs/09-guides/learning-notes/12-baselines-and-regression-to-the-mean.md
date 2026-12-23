# Learning note 12: baselines, measured change and regression to the mean

## Freeze the starting point
To say how much a student moved, you need a **baseline**: where they started. ResultGen stores it on
`InterventionStudent.BaselinePercent` at the moment the intervention is created, together with
`BaselineAssessmentCount` (how much evidence it came from). It is never recomputed.

Why freeze it? If the baseline were recomputed from "all scores this term", the reassessment itself would be mixed
into it and the change would shrink towards zero. In C# terms: copy the value, don't keep a reference.

```csharp
// InterventionTrackingService.CreateFromRecommendationAsync (simplified)
var mastery = MasteryCalculator.Calculate(sections, scores, threshold);
students.Add(new InterventionStudent
{
    StudentId = s.Id,
    BaselinePercent = mastery.Percent,          // a number, not a query
    BaselineAssessmentCount = mastery.AssessmentCount,
});
```

## Measured change
`change = reassessment % − baseline %`, in **percentage points** (60% → 72% is +12 points, not +20%).
`InterventionOutcomeCalculator` then reports the median (one big jump does not dominate it) and the average,
and counts Improved / About the same (within ±5 points) / Declined. Students without a reassessment are listed as
"not reassessed yet", never as 0.

## Regression to the mean
Pick the 6 lowest scorers on any test and test them again: on average they will score higher, even with no help at
all. Part of a very low score is bad luck (a bad day, a tricky question); next time the luck is ordinary.
The same happens in reverse to the top scorers.

So when students are chosen *because* they scored low, some of the "improvement" is expected anyway. That is why
the screen adds a caveat whenever a baseline is below 30%, and why ResultGen says "measured change", not "effect"
(ADR-0012).

## How would you prove an effect?
You compare with a similar group that did not get the support, ideally chosen at random. That is a research design,
not something to do to children who need help, so ResultGen reports what it can honestly measure.

## Try it
Open **Interventions → Algebra catch-up group (fictional demo)**: six students, median +11.8 points, one "about the
same" and one "declined", with all four caveats shown.
