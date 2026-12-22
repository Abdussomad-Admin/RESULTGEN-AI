namespace ResultGen.Core.Interventions;

public enum OutcomeCategory
{
    Improved,
    Same,
    Declined,
    NoReassessment,
    NoBaseline,
}

public sealed record OutcomeStudentInput(Guid StudentId, decimal? BaselinePercent, decimal? ReassessmentEarned, decimal? ReassessmentAvailable, int ReassessmentCount);

public sealed record StudentOutcome(
    Guid StudentId, decimal? BaselinePercent, decimal? LatestPercent, decimal? ChangePoints, int ReassessmentCount, OutcomeCategory Category);

public sealed record OutcomeSummary(
    int Students,
    int Reassessed,
    decimal? AverageChange,
    decimal? MedianChange,
    int Improved,
    int Same,
    int Declined,
    int NotYetReassessed,
    IReadOnlyList<string> Caveats);

public sealed record OutcomeResult(IReadOnlyList<StudentOutcome> Students, OutcomeSummary Summary);

/// <summary>
/// Measured change for an intervention (Day 5 plan, section 4; ADR-0012). Deterministic, no AI. For each student:
/// baseline mastery (frozen) versus mastery over the Diagnostic reassessments since the start, in percentage
/// points. Within ±5 points counts as "about the same". It describes a change; it never claims a cause.
/// </summary>
public static class InterventionOutcomeCalculator
{
    public const decimal SameBand = 5m;
    public const int SmallGroup = 10;
    public const decimal LowStart = 30m;

    public const string NoComparisonGroup =
        "There is no comparison group, so we cannot say the intervention caused this change: students may have improved anyway.";
    public const string DifferentTests =
        "The reassessment is a different test from the one behind the baseline and may be easier or harder.";
    public const string RegressionToMean =
        "Students chosen because their scores were very low often score higher next time anyway (regression to the mean).";
    public const string NothingYet = "No student has a reassessment score yet, so there is no measured change.";

    public static OutcomeResult Calculate(IReadOnlyList<OutcomeStudentInput> students)
    {
        var outcomes = students.Select(s =>
        {
            decimal? latest = s.ReassessmentAvailable is > 0 && s.ReassessmentEarned is not null
                ? Insights.MasteryCalculator.Percent(s.ReassessmentEarned.Value, s.ReassessmentAvailable.Value)
                : null;
            if (latest is null) return new StudentOutcome(s.StudentId, s.BaselinePercent, null, null, 0, OutcomeCategory.NoReassessment);
            if (s.BaselinePercent is null) return new StudentOutcome(s.StudentId, null, latest, null, s.ReassessmentCount, OutcomeCategory.NoBaseline);

            var change = latest.Value - s.BaselinePercent.Value;
            var category = change > SameBand ? OutcomeCategory.Improved
                : change < -SameBand ? OutcomeCategory.Declined
                : OutcomeCategory.Same;
            return new StudentOutcome(s.StudentId, s.BaselinePercent, latest, change, s.ReassessmentCount, category);
        }).ToList();

        var changes = outcomes.Select(o => o.ChangePoints).OfType<decimal>().OrderBy(c => c).ToList();
        var caveats = new List<string>();
        if (changes.Count == 0)
        {
            caveats.Add(NothingYet);
        }
        else
        {
            caveats.Add(changes.Count < SmallGroup
                ? $"Only {changes.Count} student{(changes.Count == 1 ? "" : "s")} {(changes.Count == 1 ? "has" : "have")} been reassessed, so one result can move the average a lot."
                : $"{changes.Count} students have been reassessed.");
        }

        caveats.Add(NoComparisonGroup);
        caveats.Add(DifferentTests);
        if (outcomes.Any(o => o.BaselinePercent is < LowStart)) caveats.Add(RegressionToMean);

        var summary = new OutcomeSummary(
            outcomes.Count,
            changes.Count,
            changes.Count == 0 ? null : Round(changes.Average()),
            changes.Count == 0 ? null : Round(Median(changes)),
            outcomes.Count(o => o.Category == OutcomeCategory.Improved),
            outcomes.Count(o => o.Category == OutcomeCategory.Same),
            outcomes.Count(o => o.Category == OutcomeCategory.Declined),
            outcomes.Count(o => o.Category == OutcomeCategory.NoReassessment),
            caveats);
        return new OutcomeResult(outcomes, summary);
    }

    private static decimal Median(IReadOnlyList<decimal> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2m;

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
