using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ResultGen.Core.Ai;

// ---- Input contract: what the Teacher Intervention agent is given. Pseudonyms only, never names. ----

public sealed record InterventionTopicInput(string Topic, decimal? ClassAverageMastery, int StudentsWithData, int StudentsBelowThreshold);

public sealed record InterventionStudentInput(string Student, decimal Mastery, int AssessmentCount, bool LimitedEvidence);

public sealed record WeakTopicInput(string Topic, IReadOnlyList<InterventionStudentInput> StudentsBelowThreshold);

public sealed record TeacherInterventionInput(
    string ClassName,
    string Subject,
    string Term,
    decimal ThresholdPercent,
    int ClassSize,
    IReadOnlyList<InterventionTopicInput> Topics,
    IReadOnlyList<WeakTopicInput> WeakTopics)
{
    public IEnumerable<string> AllPseudonyms() => WeakTopics.SelectMany(t => t.StudentsBelowThreshold).Select(s => s.Student).Distinct();
}

// ---- Output contract: what the agent must reply with (JSON). ----

public sealed record InterventionItem(
    string Title,
    string TargetTopic,
    IReadOnlyList<string> TargetStudents,
    string Grouping,
    IReadOnlyList<string> Activities,
    int DurationWeeks,
    string HowToReassess,
    string Rationale,
    string Confidence);

public sealed record InterventionPlan(string Summary, IReadOnlyList<InterventionItem> Interventions, string Limitations);

/// <summary>
/// Checks an agent reply against the output contract (Day 4 plan, section 4). Anything that fails is never
/// saved as a recommendation. The same rules apply to a reviewer's edited version.
/// </summary>
public static partial class InterventionPlanValidator
{
    public const int MaxSummary = 600;
    public const int MaxInterventions = 5;
    public const int MaxActivities = 5;
    public const int MaxText = 400;
    public const int MaxDurationWeeks = 6;

    public static readonly IReadOnlyList<string> Groupings = ["whole-class", "small-group", "individual"];
    public static readonly IReadOnlyList<string> Confidences = ["low", "medium", "high"];

    /// <summary>Phrases that label children instead of describing evidence. Matched as whole words, any case.</summary>
    public static readonly IReadOnlyList<string> BannedPhrases =
    [
        "lazy", "slow learner", "slow learners", "not intelligent", "unintelligent", "weak student", "weak students",
        "dull", "stupid", "dumb", "hopeless", "backward", "low iq", "not smart", "careless student", "careless students",
    ];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        WriteIndented = false,
    };

    public sealed record Result(InterventionPlan? Plan, IReadOnlyList<string> Errors)
    {
        public bool IsValid => Plan is not null && Errors.Count == 0;
    }

    /// <summary>Parses and validates a raw model reply. Tolerates a ```json code fence around the object.</summary>
    public static Result Validate(string? raw, TeacherInterventionInput input)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new Result(null, ["The reply was empty."]);

        var text = StripFence(raw);
        InterventionPlan? plan;
        try
        {
            plan = JsonSerializer.Deserialize<InterventionPlan>(text, Json);
        }
        catch (JsonException ex)
        {
            return new Result(null, [$"The reply is not valid JSON for the contract: {ex.Message}"]);
        }

        if (plan is null) return new Result(null, ["The reply was JSON null."]);
        var errors = Check(plan, input);
        return new Result(errors.Count == 0 ? plan : null, errors);
    }

    public static List<string> Check(InterventionPlan plan, TeacherInterventionInput input)
    {
        var errors = new List<string>();
        var topics = input.Topics.Select(t => t.Topic).ToHashSet(StringComparer.Ordinal);
        var students = input.AllPseudonyms().ToHashSet(StringComparer.Ordinal);

        RequireText(errors, "summary", plan.Summary, MaxSummary);
        RequireText(errors, "limitations", plan.Limitations, MaxText * 2);

        var items = plan.Interventions ?? [];
        if (items.Count is < 1 or > MaxInterventions)
        {
            errors.Add($"interventions must have 1 to {MaxInterventions} items (got {items.Count}).");
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var at = $"interventions[{i}]";
            if (item is null)
            {
                errors.Add($"{at} is null.");
                continue;
            }

            RequireText(errors, $"{at}.title", item.Title, 120);
            RequireText(errors, $"{at}.howToReassess", item.HowToReassess, MaxText);
            RequireText(errors, $"{at}.rationale", item.Rationale, MaxText);
            if (!string.IsNullOrWhiteSpace(item.Rationale) && !CitesEvidence(item.Rationale))
            {
                errors.Add($"{at}.rationale must cite the evidence (a mastery percentage or a count from the input).");
            }

            if (item.TargetTopic is null || !topics.Contains(item.TargetTopic))
            {
                errors.Add($"{at}.targetTopic '{item.TargetTopic}' is not one of the input topics.");
            }

            foreach (var student in item.TargetStudents ?? [])
            {
                if (!students.Contains(student)) errors.Add($"{at}.targetStudents contains '{student}', which is not in the input.");
            }

            if (item.Grouping is null || !Groupings.Contains(item.Grouping))
            {
                errors.Add($"{at}.grouping must be one of: {string.Join(", ", Groupings)}.");
            }

            if (item.Grouping is "small-group" or "individual" && (item.TargetStudents ?? []).Count == 0)
            {
                errors.Add($"{at}.targetStudents is required for {item.Grouping} work.");
            }

            var activities = item.Activities ?? [];
            if (activities.Count is < 1 or > MaxActivities)
            {
                errors.Add($"{at}.activities must have 1 to {MaxActivities} items.");
            }

            for (var a = 0; a < activities.Count; a++) RequireText(errors, $"{at}.activities[{a}]", activities[a], 200);

            if (item.DurationWeeks is < 1 or > MaxDurationWeeks)
            {
                errors.Add($"{at}.durationWeeks must be 1 to {MaxDurationWeeks}.");
            }

            if (item.Confidence is null || !Confidences.Contains(item.Confidence))
            {
                errors.Add($"{at}.confidence must be one of: {string.Join(", ", Confidences)}.");
            }
        }

        foreach (var phrase in BannedPhrasesIn(plan))
        {
            errors.Add($"The plan uses the phrase \"{phrase}\", which labels children. Describe the evidence instead.");
        }

        return errors;
    }

    public static IEnumerable<string> BannedPhrasesIn(InterventionPlan plan)
    {
        var text = string.Join("\n", AllText(plan)).ToLowerInvariant();
        return BannedPhrases.Where(p => Regex.IsMatch(text, $@"\b{Regex.Escape(p)}\b")).Distinct();
    }

    private static IEnumerable<string?> AllText(InterventionPlan plan)
    {
        yield return plan.Summary;
        yield return plan.Limitations;
        foreach (var item in plan.Interventions ?? [])
        {
            if (item is null) continue;
            yield return item.Title;
            yield return item.HowToReassess;
            yield return item.Rationale;
            foreach (var a in item.Activities ?? []) yield return a;
        }
    }

    private static bool CitesEvidence(string rationale) => DigitPattern().IsMatch(rationale);

    private static void RequireText(List<string> errors, string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add($"{field} is required.");
        else if (value.Length > max) errors.Add($"{field} must be at most {max} characters (got {value.Length}).");
    }

    /// <summary>Removes what some models put around the JSON: a thinking block (Gemma 4 can return
    /// &lt;thought&gt;...&lt;/thought&gt; in the content), a ```json fence, or a sentence before or after the object.
    /// Only the outer object is then parsed and fully validated.</summary>
    internal static string StripFence(string raw)
    {
        var text = ThinkingBlock().Replace(raw, string.Empty).Trim();
        var unclosed = text.IndexOf("<thought>", StringComparison.OrdinalIgnoreCase);
        if (unclosed >= 0 && text.IndexOf('{') > unclosed) text = text[(text.IndexOf('{'))..];
        var first = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        if (!text.StartsWith("```", StringComparison.Ordinal) && first > 0 && last > first) return text[first..(last + 1)];
        return StripCodeFence(text);
    }

    private static string StripCodeFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal)) return text;
        var firstNewline = text.IndexOf('\n');
        var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
        return firstNewline > 0 && lastFence > firstNewline ? text[(firstNewline + 1)..lastFence].Trim() : text.Trim('`');
    }

    [GeneratedRegex(@"<(thought|think|thinking)>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ThinkingBlock();

    [GeneratedRegex(@"\d")]
    private static partial Regex DigitPattern();
}
