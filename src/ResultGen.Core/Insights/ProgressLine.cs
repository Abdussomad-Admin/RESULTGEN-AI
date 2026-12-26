using ResultGen.Core.Assessments;

namespace ResultGen.Core.Insights;

/// <param name="Topics">The topics tested, for a short check-up that covers only some of them. Empty when all marks are untagged.</param>
public sealed record ProgressPoint(string Title, DateOnly? Date, AssessmentKind Kind, decimal Percent, IReadOnlyList<string> Topics);

/// <summary>One student's percentage in each assessment they sat, in date order. Pure. An assessment with a missing mark is
/// left out, the same rule as for results (ResultCalculator.ComponentScore).</summary>
public static class ProgressLine
{
    public static IReadOnlyList<ProgressPoint> For(MasteryInput input, Guid studentId)
    {
        var scores = input.Scores.Where(s => s.StudentId == studentId).ToDictionary(s => s.SectionId, s => s.Score);
        var topicNames = input.Topics.ToDictionary(t => t.Id, t => t.Name);
        return input.Assessments
            .Select(a => (Assessment: a, Sections: input.Sections.Where(s => s.AssessmentId == a.Id).ToList()))
            .Where(x => x.Sections.Count > 0 && x.Sections.All(s => scores.ContainsKey(s.Id)) && x.Sections.Sum(s => s.MaxScore) > 0)
            .OrderBy(x => x.Assessment.Date ?? DateOnly.MaxValue).ThenBy(x => x.Assessment.Title, StringComparer.Ordinal)
            .Select(x => new ProgressPoint(x.Assessment.Title, x.Assessment.Date, x.Assessment.Kind,
                MasteryCalculator.Percent(x.Sections.Sum(s => scores[s.Id]), x.Sections.Sum(s => s.MaxScore)),
                x.Sections.Select(s => s.TopicId).OfType<Guid>().Distinct().Where(topicNames.ContainsKey).Select(id => topicNames[id]).ToList()))
            .ToList();
    }
}

/// <param name="Percents">The student's percentage in each assessment that tested the topic, oldest first.</param>
public sealed record RepeatedWeakness(string Topic, IReadOnlyList<decimal> Percents);

/// <summary>A topic that stays weak: under the threshold in at least two assessments, and still under it in the latest one that tested
/// it. A topic the student has recovered in is not flagged. Pure.</summary>
public static class RepeatedWeaknesses
{
    public static IReadOnlyList<RepeatedWeakness> For(IEnumerable<MasteryInput> terms, Guid studentId) => terms
        .SelectMany(input =>
        {
            var scores = input.Scores.Where(s => s.StudentId == studentId).ToDictionary(s => s.SectionId, s => s.Score);
            var topics = input.Topics.ToDictionary(t => t.Id);
            return input.Assessments.SelectMany(a => input.Sections.Where(s => s.AssessmentId == a.Id && s.TopicId is { } t && topics.ContainsKey(t))
                .GroupBy(s => s.TopicId!.Value)
                .Where(g => g.All(s => scores.ContainsKey(s.Id)) && g.Sum(s => s.MaxScore) > 0)
                .Select(g => (Topic: topics[g.Key], Date: a.Date ?? DateOnly.MaxValue, a.Title, input.Threshold,
                    Percent: MasteryCalculator.Percent(g.Sum(s => scores[s.Id]), g.Sum(s => s.MaxScore)))));
        })
        .GroupBy(x => x.Topic.Id)
        .Select(g => g.OrderBy(x => x.Date).ThenBy(x => x.Title, StringComparer.Ordinal).ToList())
        .Where(g => g.Count(x => x.Percent < x.Threshold) >= 2 && g[^1].Percent < g[^1].Threshold)
        .OrderBy(g => g[^1].Percent).ThenBy(g => g[0].Topic.Name, StringComparer.Ordinal)
        .Select(g => new RepeatedWeakness(g[0].Topic.Name, g.Select(x => x.Percent).ToList()))
        .ToList();
}
