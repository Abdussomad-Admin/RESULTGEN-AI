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
