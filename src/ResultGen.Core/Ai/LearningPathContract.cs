using ResultGen.Core.Insights;

namespace ResultGen.Core.Ai;

// The Learning Path agent. Code decides the topics, their order, the number of weeks, the difficulty of each week
// and the reassessment date; the agent writes objectives, activities, questions, resources and targets.

public sealed record PathGapInput(string Topic, decimal Percent, int AssessmentCount, bool LimitedEvidence);

public sealed record PathWeekPlan(int Week, string Topic, string Difficulty);

/// <summary>No name, code, class letter or school: only "a JSS 2 student".</summary>
public sealed record LearningPathInput(
    string ClassLevel, string Subject, string Term, decimal ThresholdPercent,
    IReadOnlyList<PathGapInput> Gaps, IReadOnlyList<string> StrongTopics, IReadOnlyList<PathWeekPlan> Weeks);

public sealed record PathWeek(
    int Week, string Topic, string Difficulty, string Objective, IReadOnlyList<string> Activities,
    IReadOnlyList<string> PracticeQuestions, IReadOnlyList<string> Resources, string Target);

public sealed record LearningPathContent(string Summary, IReadOnlyList<PathWeek> Weeks, string Limitations);

public static class LearningPathPlanner
{
    public const int MaxTopics = 3;
    public const int MaxWeeks = 6;
    public static readonly IReadOnlyList<string> Difficulties = ["foundation", "building", "stretch"];

    /// <summary>Below this a topic starts at "foundation".</summary>
    public const decimal FoundationBelow = 30m;

    /// <summary>The student's weakest topics (at most 3) in teaching order, two weeks each, one difficulty step up in
    /// the second week.</summary>
    public static (IReadOnlyList<PathGapInput> Gaps, IReadOnlyList<PathWeekPlan> Weeks) Plan(StudentMastery student, IReadOnlyList<MasteryTopic> topics)
    {
        var byId = topics.ToDictionary(t => t.Id);
        var chosen = student.Topics.Where(t => t.Level == MasteryLevel.Gap).OrderBy(t => t.Percent).Take(MaxTopics)
            .OrderBy(t => byId[t.TopicId].Order).ThenBy(t => byId[t.TopicId].Name, StringComparer.Ordinal).ToList();
        var weeks = new List<PathWeekPlan>();
        foreach (var topic in chosen)
        {
            var start = topic.Percent < FoundationBelow ? 0 : 1;
            weeks.Add(new PathWeekPlan(weeks.Count + 1, byId[topic.TopicId].Name, Difficulties[start]));
            weeks.Add(new PathWeekPlan(weeks.Count + 1, byId[topic.TopicId].Name, Difficulties[start + 1]));
        }

        return (chosen.Select(t => new PathGapInput(byId[t.TopicId].Name, t.Percent!.Value, t.AssessmentCount, t.LimitedEvidence)).ToList(), weeks);
    }

    /// <summary>The next Monday after today (never today), so a teacher has time to review the path.</summary>
    public static DateOnly StartDate(DateOnly today)
    {
        var days = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(days == 0 ? 7 : days);
    }

    public static DateOnly ReassessmentDate(DateOnly start, int weeks) => start.AddDays(7 * weeks);
}

public static class LearningPathValidator
{
    public static (LearningPathContent? Value, IReadOnlyList<string> Errors) Validate(string? raw, LearningPathInput input) =>
        AgentText.Read<LearningPathContent>(raw, content => Check(content, input));

    public static List<string> Check(LearningPathContent content, LearningPathInput input)
    {
        var errors = new List<string>();
        AgentText.Require(errors, "summary", content.Summary, 600);
        AgentText.Require(errors, "limitations", content.Limitations, 600);
        var weeks = content.Weeks ?? [];
        if (weeks.Count != input.Weeks.Count) errors.Add($"weeks must have exactly {input.Weeks.Count} items, one for each planned week (got {weeks.Count}).");
        for (var i = 0; i < Math.Min(weeks.Count, input.Weeks.Count); i++)
        {
            var (week, plan) = (weeks[i], input.Weeks[i]);
            var at = $"weeks[{i}]";
            if (week is null) { errors.Add($"{at} is null."); continue; }
            if (week.Week != plan.Week || week.Topic != plan.Topic || week.Difficulty != plan.Difficulty)
                errors.Add($"{at} must be week {plan.Week}, topic '{plan.Topic}', difficulty '{plan.Difficulty}', as planned.");
            AgentText.Require(errors, $"{at}.objective", week.Objective, 300);
            AgentText.Require(errors, $"{at}.target", week.Target, 300);
            List(errors, $"{at}.activities", week.Activities, 1, 4);
            List(errors, $"{at}.practiceQuestions", week.PracticeQuestions, 2, 5);
            List(errors, $"{at}.resources", week.Resources, 1, 3);
        }

        var good = weeks.OfType<PathWeek>().ToList();
        var resources = good.SelectMany(w => w.Resources ?? []).ToList();
        var wording = good.SelectMany(w => new[] { w.Objective, w.Target }).Append(content.Summary).Append(content.Limitations).ToList();
        var all = wording.Concat(resources).Concat(good.SelectMany(w => (w.Activities ?? []).Concat(w.PracticeQuestions ?? []))).ToList();
        AgentText.BanLabels(errors, all);
        AgentText.Ban(errors, wording, ParentReportValidator.PredictionPhrases, "Do not predict what will happen.");
        AgentText.Ban(errors, wording, ParentReportValidator.ComparisonPhrases, "Never compare the student with others.");
        AgentText.Ban(errors, resources.Concat(good.SelectMany(w => w.Activities ?? [])), ParentReportValidator.PaidHelpPhrases, "Use only free, everyday resources.");
        if (all.Any(t => t is not null && (t.Contains("http", StringComparison.OrdinalIgnoreCase) || t.Contains("www.", StringComparison.OrdinalIgnoreCase))))
            errors.Add("Do not give web links: they cannot be checked. Name a textbook chapter or everyday material instead.");
        return errors;
    }

    private static void List(List<string> errors, string field, IReadOnlyList<string>? items, int min, int max)
    {
        if (items is null || items.Count < min || items.Count > max) errors.Add($"{field} must have {min} to {max} items (got {items?.Count ?? 0}).");
        for (var i = 0; i < (items?.Count ?? 0); i++) AgentText.Require(errors, $"{field}[{i}]", items![i], 300);
    }
}
