using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResultGen.Core.Ai;

// ---- Input: what the Parent Insight agent is given. No name, pseudonym, class name or school name. ----

/// <summary>A published subject result. No class position: parents' reports never compare children.</summary>
public sealed record ParentSubjectInput(string Subject, decimal? Total, string? Grade);

/// <summary>A topic figure (percent of marks) with the number of assessments behind it.</summary>
public sealed record ParentTopicInput(string Subject, string Topic, decimal Percent, int AssessmentCount);

/// <summary>An approved intervention the child is part of.</summary>
public sealed record ParentSupportInput(string Subject, string Topic, string WhatTheSchoolIsDoing);

public sealed record ParentInsightInput(
    string ClassLevel,
    string Term,
    IReadOnlyList<ParentSubjectInput> Subjects,
    decimal? Average,
    IReadOnlyList<ParentTopicInput> Strengths,
    IReadOnlyList<ParentTopicInput> TopicsToWorkOn,
    IReadOnlyList<ParentSupportInput> SchoolSupport)
{
    public IEnumerable<(string Subject, string Topic)> AllTopics() =>
        Strengths.Concat(TopicsToWorkOn).Select(t => (t.Subject, t.Topic)).Concat(SchoolSupport.Select(s => (s.Subject, s.Topic)));
}

// ---- Output: the report, validated before anyone sees it. ----

public sealed record ParentStrength(string Subject, string? Topic, string Explanation);

public sealed record ParentArea(string Subject, string Topic, string Explanation, string Evidence);

public sealed record ParentReportContent(
    string Headline,
    IReadOnlyList<ParentStrength> Strengths,
    IReadOnlyList<ParentArea> AreasToImprove,
    IReadOnlyList<string> HomeSupport,
    string? SchoolSupport,
    string Limitations);

/// <summary>
/// The Parent Insight agent's output contract (Day 5 plan, section 3; FR-6.2). Simple, respectful English:
/// no jargon, no comparison with classmates, no predictions, no labels, no paid tutoring, short sentences,
/// subjects and topics only from the input.
/// </summary>
public static partial class ParentReportValidator
{
    public const int MaxStrengths = 4;
    public const int MaxAreas = 3;
    public const int MaxHomeSupport = 5;
    public const int MaxWordsPerSentence = 30;

    /// <summary>Labels (the Day 4 list plus parent-specific ones).</summary>
    public static readonly IReadOnlyList<string> LabelPhrases =
    [
        .. InterventionPlanValidator.BannedPhrases,
        "below average", "above average", "failing", "failure", "behind the class", "weak child", "poor student", "poor pupil",
    ];

    public static readonly IReadOnlyList<string> ComparisonPhrases =
    [
        "classmates", "classmate", "other students", "other pupils", "other children", "rest of the class", "top of the class",
        "bottom of the class", "best in the class", "worst in the class", "compared to", "compared with", "class position",
        "position in class", "ranked", "ranking",
    ];

    public static readonly IReadOnlyList<string> PredictionPhrases =
    [
        "will fail", "will never", "will not pass", "won't pass", "will pass", "will struggle", "in the future", "destined", "bound to",
    ];

    public static readonly IReadOnlyList<string> JargonWords = ["mastery", "percentile", "proficiency", "threshold", "pseudonym", "diagnostic"];

    /// <summary>Checked in homeSupport only: activities must be free.</summary>
    public static readonly IReadOnlyList<string> PaidHelpPhrases =
        ["tutor", "tutoring", "tutors", "private lessons", "extra lessons", "lesson teacher", "pay for", "paid", "buy", "purchase", "subscription"];

    public sealed record Result(ParentReportContent? Report, IReadOnlyList<string> Errors)
    {
        public bool IsValid => Report is not null && Errors.Count == 0;
    }

    public static Result Validate(string? raw, ParentInsightInput input)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new Result(null, ["The reply was empty."]);
        ParentReportContent? report;
        try
        {
            report = JsonSerializer.Deserialize<ParentReportContent>(InterventionPlanValidator.StripFence(raw), InterventionPlanValidator.Json);
        }
        catch (JsonException ex)
        {
            return new Result(null, [$"The reply is not valid JSON for the contract: {ex.Message}"]);
        }

        if (report is null) return new Result(null, ["The reply was JSON null."]);
        var errors = Check(report, input);
        return new Result(errors.Count == 0 ? report : null, errors);
    }

    public static List<string> Check(ParentReportContent report, ParentInsightInput input)
    {
        var errors = new List<string>();
        var subjects = input.Subjects.Select(s => s.Subject).ToHashSet(StringComparer.Ordinal);
        var topics = input.AllTopics().ToHashSet();

        RequireText(errors, "headline", report.Headline, 200);
        RequireText(errors, "limitations", report.Limitations, 500);

        var strengths = report.Strengths ?? [];
        if (strengths.Count is < 1 or > MaxStrengths) errors.Add($"strengths must have 1 to {MaxStrengths} items (got {strengths.Count}).");
        for (var i = 0; i < strengths.Count; i++)
        {
            var s = strengths[i];
            if (s is null) { errors.Add($"strengths[{i}] is null."); continue; }
            if (s.Subject is null || !subjects.Contains(s.Subject)) errors.Add($"strengths[{i}].subject '{s.Subject}' is not one of the input subjects.");
            if (!string.IsNullOrWhiteSpace(s.Topic) && !topics.Contains((s.Subject ?? "", s.Topic)))
                errors.Add($"strengths[{i}].topic '{s.Topic}' is not an input topic of {s.Subject}.");
            RequireText(errors, $"strengths[{i}].explanation", s.Explanation, 400);
        }

        var areas = report.AreasToImprove ?? [];
        if (areas.Count > MaxAreas) errors.Add($"areasToImprove must have at most {MaxAreas} items (got {areas.Count}).");
        for (var i = 0; i < areas.Count; i++)
        {
            var a = areas[i];
            if (a is null) { errors.Add($"areasToImprove[{i}] is null."); continue; }
            if (a.Topic is null || !topics.Contains((a.Subject ?? "", a.Topic)))
                errors.Add($"areasToImprove[{i}] '{a.Subject}: {a.Topic}' is not a subject and topic from the input.");
            RequireText(errors, $"areasToImprove[{i}].explanation", a.Explanation, 400);
            RequireText(errors, $"areasToImprove[{i}].evidence", a.Evidence, 300);
            if (!string.IsNullOrWhiteSpace(a.Evidence) && !Digit().IsMatch(a.Evidence))
                errors.Add($"areasToImprove[{i}].evidence must cite the marks (a number from the input).");
        }

        var home = report.HomeSupport ?? [];
        if (home.Count is < 1 or > MaxHomeSupport) errors.Add($"homeSupport must have 1 to {MaxHomeSupport} items (got {home.Count}).");
        for (var i = 0; i < home.Count; i++) RequireText(errors, $"homeSupport[{i}]", home[i], 250);
        foreach (var phrase in Find(string.Join("\n", home), PaidHelpPhrases))
            errors.Add($"homeSupport mentions \"{phrase}\". Suggest only free activities a parent can do at home.");

        if (input.SchoolSupport.Count == 0 && !string.IsNullOrWhiteSpace(report.SchoolSupport))
            errors.Add("schoolSupport must be empty: the input has no approved school support for this child.");
        if (input.SchoolSupport.Count > 0) RequireText(errors, "schoolSupport", report.SchoolSupport, 400);

        var all = string.Join("\n", AllText(report));
        foreach (var p in Find(all, LabelPhrases)) errors.Add($"The report uses \"{p}\", which labels the child. Describe what they can do and what to practise.");
        foreach (var p in Find(all, ComparisonPhrases)) errors.Add($"The report uses \"{p}\". Never compare the child with other children.");
        foreach (var p in Find(all, PredictionPhrases)) errors.Add($"The report uses \"{p}\". Do not predict the child's future.");
        foreach (var p in Find(all, JargonWords)) errors.Add($"The report uses the word \"{p}\". Use everyday words for parents.");
        if (Pseudonym().IsMatch(all)) errors.Add("The report contains a student code. Refer to the child only as \"your child\".");

        foreach (var sentence in Sentences().Split(all).Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            var words = sentence.Split((char[])[' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;
            if (words > MaxWordsPerSentence)
            {
                errors.Add($"A sentence has {words} words; keep sentences under {MaxWordsPerSentence} words for parents.");
                break;
            }
        }

        return errors;
    }

    private static IEnumerable<string?> AllText(ParentReportContent r)
    {
        yield return r.Headline;
        yield return r.SchoolSupport;
        yield return r.Limitations;
        foreach (var s in r.Strengths ?? []) yield return s?.Explanation;
        foreach (var a in r.AreasToImprove ?? [])
        {
            yield return a?.Explanation;
            yield return a?.Evidence;
        }

        foreach (var h in r.HomeSupport ?? []) yield return h;
    }

    private static IEnumerable<string> Find(string text, IEnumerable<string> phrases)
    {
        var lower = text.ToLowerInvariant();
        return phrases.Where(p => Regex.IsMatch(lower, $@"\b{Regex.Escape(p)}\b")).Distinct();
    }

    private static void RequireText(List<string> errors, string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add($"{field} is required.");
        else if (value.Length > max) errors.Add($"{field} must be at most {max} characters (got {value.Length}).");
    }

    [GeneratedRegex(@"\d")]
    private static partial Regex Digit();

    [GeneratedRegex(@"\bS-\d{2,}\b")]
    private static partial Regex Pseudonym();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n")]
    private static partial Regex Sentences();
}
