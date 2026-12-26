using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;

namespace ResultGen.Core.Ai;

// Typed evidence and output contracts of the four class analysis agents. All numbers are computed here, in pure
// C# with no database; the agents only put them into words. Student codes only, never names.

/// <summary>What the Performance Analysis, Learning Gap Detection and Progress Monitoring agents reply with.</summary>
public sealed record AnalysisPoint(string Topic, string Observation, string Evidence, string NextStep);

public sealed record AnalysisReport(string Summary, IReadOnlyList<AnalysisPoint> Points, string Limitations);

public static class AnalysisReportValidator
{
    public const int MaxPoints = 6;

    /// <param name="topics">The values "topic" may have.</param>
    /// <param name="evidenceJson">The evidence sent to the model: the only source of numbers.</param>
    /// <param name="noCause">True for progress monitoring: a change must not be explained by the support given.</param>
    public static List<string> Check(AnalysisReport report, IReadOnlyCollection<string> topics, string evidenceJson, bool noCause = false)
    {
        var errors = new List<string>();
        AgentText.Require(errors, "summary", report.Summary, 600);
        AgentText.Require(errors, "limitations", report.Limitations, 600);
        var points = report.Points ?? [];
        if (points.Count is < 1 or > MaxPoints) errors.Add($"points must have 1 to {MaxPoints} items (got {points.Count}).");
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (p is null) { errors.Add($"points[{i}] is null."); continue; }
            if (p.Topic is null || !topics.Contains(p.Topic)) errors.Add($"points[{i}].topic '{p.Topic}' is not in the evidence.");
            AgentText.Require(errors, $"points[{i}].observation", p.Observation, 400);
            AgentText.Require(errors, $"points[{i}].evidence", p.Evidence, 300);
            AgentText.Require(errors, $"points[{i}].nextStep", p.NextStep, 300);
            if (!string.IsNullOrWhiteSpace(p.Evidence) && !AgentText.HasNumber(p.Evidence)) errors.Add($"points[{i}].evidence must quote a number from the evidence.");
        }

        var findings = new[] { report.Summary }.Concat(points.OfType<AnalysisPoint>().SelectMany(p => new[] { p.Observation, p.Evidence })).ToList();
        var all = findings.Append(report.Limitations).Concat(points.OfType<AnalysisPoint>().Select(p => p.NextStep)).ToList();
        AgentText.BanLabels(errors, all);
        AgentText.NoFieldNames(errors, all);
        AgentText.Ban(errors, all, ParentReportValidator.PredictionPhrases, "Do not predict what will happen.");
        AgentText.OnlyNumbersFrom(errors, findings, evidenceJson);
        if (noCause) AgentText.Ban(errors, findings, AgentText.CausalPhrases, "Describe the measured change only; it does not show a cause.");
        return errors;
    }
}

// ---- Assessment Intelligence ----

public sealed record SectionCheck(string Section, Guid SectionId, string? Topic, decimal MaxScore, string? Question = null);

public sealed record AssessmentStructure(string Assessment, string Title, string Kind, decimal MaxScore, bool HasScores, IReadOnlyList<SectionCheck> Sections);

/// <summary>What the code found. Section ids stay in our database: <see cref="ForModel"/> leaves them out.</summary>
public sealed record AssessmentCheck(string Subject, IReadOnlyList<string> Topics, IReadOnlyList<AssessmentStructure> Assessments, IReadOnlyList<string> Issues)
{
    public IEnumerable<SectionCheck> Unmapped => Assessments.SelectMany(a => a.Sections).Where(s => s.Topic is null);

    public object ForModel() => new
    {
        Subject,
        Topics,
        Assessments = Assessments.Select(a => new
        {
            a.Assessment, a.Title, a.Kind, a.MaxScore,
            Sections = a.Sections.Select((s, i) => new { s.Section, Position = i + 1, s.Topic, s.MaxScore, s.Question }),
        }),
        Issues,
    };
}

public sealed record TopicSuggestion(string Section, string Topic, string Reason);

public sealed record AssessmentAdvice(string Summary, IReadOnlyList<TopicSuggestion> Suggestions, string Limitations);

public static class AssessmentStructureChecker
{
    public static AssessmentCheck Check(string subject, MasteryInput input)
    {
        var topics = input.Topics.ToDictionary(t => t.Id, t => t.Name);
        var scored = input.Scores.Select(s => s.SectionId).ToHashSet();
        var structures = input.Assessments.OrderBy(a => a.Date ?? DateOnly.MaxValue).ThenBy(a => a.Title, StringComparer.Ordinal).Select((a, i) =>
        {
            var sections = input.Sections.Where(s => s.AssessmentId == a.Id).ToList();
            return new AssessmentStructure($"A{i + 1}", a.Title, a.Kind == AssessmentKind.Diagnostic ? "diagnostic" : "term", sections.Sum(s => s.MaxScore),
                sections.Any(s => scored.Contains(s.Id)),
                sections.Select((s, n) => new SectionCheck($"A{i + 1}-{n + 1}", s.Id, s.TopicId is { } t ? topics.GetValueOrDefault(t) : null, s.MaxScore, s.Text)).ToList());
        }).ToList();

        var issues = new List<string>();
        foreach (var a in structures)
        {
            var unmapped = a.Sections.Count(s => s.Topic is null);
            if (a.Sections.Count == 0) issues.Add($"{a.Title}: no sections, so its scores say nothing about topics.");
            else if (unmapped > 0) issues.Add($"{a.Title}: {unmapped} of {a.Sections.Count} sections have no topic, so their scores are left out of topic figures.");
            if (a.Sections.Count > 0 && !a.HasScores) issues.Add($"{a.Title}: no scores entered yet.");
        }

        foreach (var topic in input.Topics)
        {
            var count = structures.Count(a => a.Sections.Any(s => s.Topic == topic.Name));
            if (count == 0) issues.Add($"{topic.Name}: not tested in any assessment this term.");
            else if (count == 1) issues.Add($"{topic.Name}: tested in only 1 assessment, so its figures are limited evidence.");
        }

        return new AssessmentCheck(subject, input.Topics.Select(t => t.Name).ToList(), structures, issues);
    }

    public static List<string> CheckAdvice(AssessmentAdvice advice, AssessmentCheck check)
    {
        var errors = new List<string>();
        AgentText.Require(errors, "summary", advice.Summary, 600);
        AgentText.Require(errors, "limitations", advice.Limitations, 600);
        var unmapped = check.Unmapped.Select(s => s.Section).ToHashSet();
        var suggestions = advice.Suggestions ?? [];
        for (var i = 0; i < suggestions.Count; i++)
        {
            var s = suggestions[i];
            if (s is null) { errors.Add($"suggestions[{i}] is null."); continue; }
            if (s.Section is null || !unmapped.Contains(s.Section)) errors.Add($"suggestions[{i}].section '{s.Section}' is not a section without a topic.");
            if (s.Topic is null || !check.Topics.Contains(s.Topic)) errors.Add($"suggestions[{i}].topic '{s.Topic}' is not one of the subject's topics.");
            AgentText.Require(errors, $"suggestions[{i}].reason", s.Reason, 300);
        }

        if (suggestions.OfType<TopicSuggestion>().GroupBy(s => s.Section).Any(g => g.Count() > 1)) errors.Add("Give at most one suggestion per section.");
        AgentText.BanLabels(errors, suggestions.OfType<TopicSuggestion>().Select(s => s.Reason).Append(advice.Summary).Append(advice.Limitations));
        return errors;
    }
}

// ---- Performance Analysis ----

public sealed record TopicPerformance(
    string Topic, decimal AveragePercent, decimal MedianPercent, decimal LowestPercent, decimal HighestPercent, decimal RangePoints,
    int StudentsWithData, int StudentsBelowThreshold, int StudentsStrong);

public sealed record AssessmentPerformance(string Assessment, string Kind, decimal AveragePercent, int StudentsScored);

public sealed record ClassPerformance(
    string ClassName, string Subject, string Term, int ClassSize, decimal ThresholdPercent, decimal StrongFromPercent,
    IReadOnlyList<TopicPerformance> TopicsWeakestFirst, IReadOnlyList<AssessmentPerformance> AssessmentsInOrder,
    decimal? PointsBetweenWeakestAndStrongestTopic);

public static class PerformanceCalculator
{
    public static ClassPerformance Calculate(string className, string subject, string term, MasteryInput input, MasteryResult mastery)
    {
        var topics = mastery.TopicsWeakestFirst.Where(t => t.AverageMastery is not null).Select(t =>
        {
            var percents = mastery.Students.Select(s => s.Topics.Single(x => x.TopicId == t.TopicId).Percent).OfType<decimal>().Order().ToList();
            var median = percents.Count % 2 == 1 ? percents[percents.Count / 2] : (percents[percents.Count / 2 - 1] + percents[percents.Count / 2]) / 2m;
            return new TopicPerformance(t.Name, t.AverageMastery!.Value, Round(median), percents[0], percents[^1], percents[^1] - percents[0],
                t.StudentsWithData, t.StudentsBelowThreshold, percents.Count(p => p >= MasteryCalculator.StrengthFrom));
        }).ToList();

        var sections = input.Sections.Where(s => s.MaxScore > 0).ToDictionary(s => s.Id);
        var assessments = input.Assessments.OrderBy(a => a.Date ?? DateOnly.MaxValue).ThenBy(a => a.Title, StringComparer.Ordinal)
            .Select((a, i) => (Label: $"A{i + 1}", a.Kind, Percents: input.Scores
                .Where(s => sections.TryGetValue(s.SectionId, out var section) && section.AssessmentId == a.Id)
                .GroupBy(s => s.StudentId)
                .Select(g => MasteryCalculator.Percent(g.Sum(s => s.Score), g.Sum(s => sections[s.SectionId].MaxScore))).ToList()))
            .Where(a => a.Percents.Count > 0)
            .Select(a => new AssessmentPerformance(a.Label, a.Kind == AssessmentKind.Diagnostic ? "diagnostic" : "term", Round(a.Percents.Average()), a.Percents.Count))
            .ToList();

        return new ClassPerformance(className, subject, term, input.Students.Count, input.Threshold, MasteryCalculator.StrengthFrom, topics, assessments,
            topics.Count < 2 ? null : topics[^1].AveragePercent - topics[0].AveragePercent);
    }

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}

// ---- Learning Gap Detection ----

public sealed record GapStudent(string Student, decimal Percent, int AssessmentCount, bool LimitedEvidence);

/// <param name="Spread">"whole class" when the class average is below the threshold, "group" for 3 or more students, else "individual".</param>
/// <param name="EvidenceStrength">"limited" when most of these students were tested in one assessment only.</param>
public sealed record TopicGap(
    string Topic, decimal ClassAveragePercent, int StudentsBelowThreshold, string Spread, string EvidenceStrength, IReadOnlyList<GapStudent> Students);

/// <summary>The deterministic gaps, and the order in which students should get a learning path.</summary>
public sealed record GapDetection(
    string ClassName, string Subject, string Term, decimal ThresholdPercent, int ClassSize,
    IReadOnlyList<TopicGap> Gaps, IReadOnlyList<string> PriorityStudents);

public static class GapDetector
{
    public static GapDetection Detect(string className, string subject, string term, decimal threshold, MasteryResult mastery, IReadOnlyDictionary<Guid, string> pseudonyms)
    {
        var gaps = mastery.TopicsWeakestFirst.Where(t => t.StudentsBelowThreshold > 0).Select(t =>
        {
            var students = mastery.Students
                .Select(s => (Code: pseudonyms[s.StudentId], Topic: s.Topics.Single(x => x.TopicId == t.TopicId)))
                .Where(x => x.Topic.Level == MasteryLevel.Gap)
                .OrderBy(x => x.Topic.Percent).ThenBy(x => x.Code, StringComparer.Ordinal)
                .Select(x => new GapStudent(x.Code, x.Topic.Percent!.Value, x.Topic.AssessmentCount, x.Topic.LimitedEvidence)).ToList();
            return new TopicGap(t.Name, t.AverageMastery!.Value, students.Count,
                t.AverageMastery < threshold ? "whole class" : students.Count >= 3 ? "group" : "individual",
                students.Count(s => s.LimitedEvidence) * 2 > students.Count ? "limited" : "good", students);
        }).ToList();

        // Most topics below the threshold first, then the lowest figure.
        var priority = gaps.SelectMany(g => g.Students).GroupBy(s => s.Student)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Min(s => s.Percent)).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).ToList();
        return new GapDetection(className, subject, term, threshold, mastery.Students.Count, gaps, priority);
    }
}

// ---- Progress Monitoring ----

public sealed record ProgressItem(
    string Group, string Topic, int Students, int Reassessed, decimal? AverageChangePoints, decimal? MedianChangePoints,
    int Improved, int AboutTheSame, int Declined, int NotYetReassessed);

/// <summary>Caveats come from the outcome calculator (ADR-0012) and are always shown next to the wording.</summary>
public sealed record ProgressEvidence(string ClassName, string Subject, decimal AboutTheSameWithinPoints, IReadOnlyList<ProgressItem> Groups, IReadOnlyList<string> Caveats);
