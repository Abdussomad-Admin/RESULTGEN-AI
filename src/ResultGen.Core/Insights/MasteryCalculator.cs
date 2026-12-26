using ResultGen.Core.Assessments;

namespace ResultGen.Core.Insights;

// Inputs: one class, one subject, one term. Plain records so the calculator needs no database.
public sealed record MasteryTopic(Guid Id, string Name, int Order);

public sealed record MasteryAssessment(Guid Id, string Title, AssessmentKind Kind, DateOnly? Date);

/// <summary>What was marked: one topic section, or one question when the assessment is marked question by question (ADR-0017).</summary>
public sealed record MasterySection(Guid Id, Guid AssessmentId, Guid? TopicId, decimal MaxScore, bool IsQuestion = false, string? Text = null);

/// <summary>A recorded score. A section with no score for a student means the student was absent.</summary>
public sealed record MasteryScore(Guid SectionId, Guid StudentId, decimal Score);

public sealed record MasteryInput(
    IReadOnlyList<MasteryTopic> Topics,
    IReadOnlyList<Guid> Students,
    IReadOnlyList<MasteryAssessment> Assessments,
    IReadOnlyList<MasterySection> Sections,
    IReadOnlyList<MasteryScore> Scores,
    decimal Threshold);

public enum MasteryLevel
{
    /// <summary>No scored topic section for this student and topic.</summary>
    NoData,

    /// <summary>Below the school's threshold (default 50%).</summary>
    Gap,

    /// <summary>Between the threshold and 70%.</summary>
    Developing,

    /// <summary>70% or more.</summary>
    Strength,
}

/// <summary>One assessment behind a mastery figure: the "why" a teacher can check.</summary>
/// <param name="QuestionCount">Questions on this topic, or null when it was marked as one topic section.</param>
public sealed record EvidenceItem(Guid AssessmentId, string AssessmentTitle, AssessmentKind Kind, DateOnly? Date, decimal Score, decimal MaxScore, int? QuestionCount = null);

/// <summary>How much marked work a figure rests on. It says nothing about the student.</summary>
public enum EvidenceConfidence
{
    /// <summary>One assessment, with fewer than 5 questions or marked only as one section.</summary>
    Low,
    Medium,

    /// <summary>Three or more assessments, or two with at least 8 questions in total.</summary>
    High,
}

public sealed record TopicMastery(
    Guid TopicId,
    decimal Earned,
    decimal Available,
    decimal? Percent,
    int AssessmentCount,
    MasteryLevel Level,
    bool LimitedEvidence,
    IReadOnlyList<EvidenceItem> Evidence,
    int QuestionCount = 0,
    EvidenceConfidence Confidence = EvidenceConfidence.Low);

public sealed record StudentMastery(Guid StudentId, IReadOnlyList<TopicMastery> Topics);

public sealed record ClassTopicSummary(
    Guid TopicId,
    string Name,
    int Order,
    decimal? AverageMastery,
    int StudentsWithData,
    int StudentsBelowThreshold);

public sealed record MasteryResult(
    bool EnoughData,
    string? NotEnoughDataReason,
    IReadOnlyList<StudentMastery> Students,
    IReadOnlyList<ClassTopicSummary> TopicsWeakestFirst);

/// <summary>
/// Learning analytics (Day 4 plan, part A; FR-5.1 to FR-5.4). Pure and deterministic: no database, no AI.
/// Mastery = marks earned / marks available over every topic section the student sat, in this term's CA,
/// Exam and Diagnostic assessments; where an assessment is marked by question, over its questions on the topic. Absences are left out, never counted as 0.
/// </summary>
public static class MasteryCalculator
{
    public const decimal StrengthFrom = 70m;
    public const decimal DefaultThreshold = 50m;

    public const string NoTopicSections =
        "Not enough data: this subject's assessments have no topic sections, so topic mastery cannot be measured. " +
        "Subject totals alone are never used to guess topic gaps.";

    public const string NoScores = "Not enough data: no scores have been recorded for this subject's topic sections yet.";

    /// <summary>Percent to 1 decimal place, rounding half away from zero (as on paper).</summary>
    public static decimal Percent(decimal earned, decimal available) =>
        Math.Round(earned / available * 100m, 1, MidpointRounding.AwayFromZero);

    public static MasteryLevel LevelFor(decimal? percent, decimal threshold) => percent switch
    {
        null => MasteryLevel.NoData,
        var p when p < threshold => MasteryLevel.Gap,
        var p when p >= StrengthFrom => MasteryLevel.Strength,
        _ => MasteryLevel.Developing,
    };

    public static EvidenceConfidence ConfidenceFor(int assessments, int questions) =>
        assessments >= 3 || (assessments == 2 && questions >= 8) ? EvidenceConfidence.High
        : assessments == 2 || questions >= 5 ? EvidenceConfidence.Medium
        : EvidenceConfidence.Low;

    public static MasteryResult Calculate(MasteryInput input)
    {
        var assessments = input.Assessments.ToDictionary(a => a.Id);
        var topicSections = input.Sections
            .Where(s => s.TopicId is not null && assessments.ContainsKey(s.AssessmentId) && s.MaxScore > 0)
            .ToDictionary(s => s.Id);

        if (topicSections.Count == 0)
        {
            return new MasteryResult(false, NoTopicSections, [], []);
        }

        var scored = input.Scores.Where(s => topicSections.ContainsKey(s.SectionId)).ToList();
        if (scored.Count == 0)
        {
            return new MasteryResult(false, NoScores, [], []);
        }

        var byStudentTopic = scored
            .GroupBy(s => (s.StudentId, TopicId: topicSections[s.SectionId].TopicId!.Value))
            .ToDictionary(g => g.Key, g => g.ToList());

        var students = input.Students.Select(studentId => new StudentMastery(studentId, input.Topics.Select(topic =>
        {
            if (!byStudentTopic.TryGetValue((studentId, topic.Id), out var scores))
            {
                return new TopicMastery(topic.Id, 0, 0, null, 0, MasteryLevel.NoData, false, []);
            }

            var evidence = scores
                .GroupBy(s => topicSections[s.SectionId].AssessmentId)
                .Select(g =>
                {
                    var assessment = assessments[g.Key];
                    var parts = g.Select(s => topicSections[s.SectionId]).ToList();
                    var questions = parts.Count(p => p.IsQuestion);
                    return new EvidenceItem(assessment.Id, assessment.Title, assessment.Kind, assessment.Date, g.Sum(s => s.Score), parts.Sum(p => p.MaxScore),
                        questions == 0 ? null : questions);
                })
                .OrderBy(e => e.Date ?? DateOnly.MaxValue).ThenBy(e => e.AssessmentTitle, StringComparer.Ordinal)
                .ToList();
            var earned = evidence.Sum(e => e.Score);
            var available = evidence.Sum(e => e.MaxScore);
            var percent = Percent(earned, available);
            var assessmentCount = evidence.Count;
            var questionCount = evidence.Sum(e => e.QuestionCount ?? 0);
            var confidence = ConfidenceFor(assessmentCount, questionCount);
            return new TopicMastery(topic.Id, earned, available, percent, assessmentCount,
                LevelFor(percent, input.Threshold), confidence == EvidenceConfidence.Low, evidence, questionCount, confidence);
        }).ToList())).ToList();

        var summaries = input.Topics.Select(topic =>
        {
            var percents = students.Select(s => s.Topics.Single(t => t.TopicId == topic.Id).Percent).OfType<decimal>().ToList();
            decimal? average = percents.Count == 0 ? null : Math.Round(percents.Average(), 1, MidpointRounding.AwayFromZero);
            return new ClassTopicSummary(topic.Id, topic.Name, topic.Order, average, percents.Count, percents.Count(p => p < input.Threshold));
        });

        // Weakest first; topics without data go last, in their usual order.
        var weakestFirst = summaries
            .OrderBy(t => t.AverageMastery is null)
            .ThenBy(t => t.AverageMastery)
            .ThenBy(t => t.Order)
            .ToList();

        return new MasteryResult(true, null, students, weakestFirst);
    }
}
