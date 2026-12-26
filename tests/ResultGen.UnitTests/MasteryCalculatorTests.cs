using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;

namespace ResultGen.UnitTests;

/// <summary>Day 4 plan, part A: topic mastery, gaps, limited evidence and "not enough data".</summary>
public sealed class MasteryCalculatorTests
{
    private static readonly MasteryTopic Number = new(Guid.NewGuid(), "Number", 1);
    private static readonly MasteryTopic Algebra = new(Guid.NewGuid(), "Algebra", 2);
    private static readonly MasteryTopic Geometry = new(Guid.NewGuid(), "Geometry", 3);
    private static readonly MasteryAssessment Ca = new(Guid.NewGuid(), "First term CA", AssessmentKind.TermComponent, new DateOnly(2026, 10, 20));
    private static readonly MasteryAssessment Exam = new(Guid.NewGuid(), "First term examination", AssessmentKind.TermComponent, new DateOnly(2026, 12, 10));
    private static readonly MasteryAssessment Check = new(Guid.NewGuid(), "Algebra check", AssessmentKind.Diagnostic, new DateOnly(2026, 11, 5));

    private static MasterySection Section(MasteryAssessment a, MasteryTopic? t, decimal max) => new(Guid.NewGuid(), a.Id, t?.Id, max);

    private static MasteryInput Input(
        IReadOnlyList<Guid> students, IReadOnlyList<MasterySection> sections, IReadOnlyList<MasteryScore> scores, decimal threshold = 50m) =>
        new([Number, Algebra, Geometry], students, [Ca, Exam, Check], sections, scores, threshold);

    private static TopicMastery Of(MasteryResult result, Guid student, MasteryTopic topic) =>
        result.Students.Single(s => s.StudentId == student).Topics.Single(t => t.TopicId == topic.Id);

    [Fact]
    public void Mastery_is_marks_earned_over_marks_available_across_assessments()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);
        var examAlg = Section(Exam, Algebra, 15);

        var result = MasteryCalculator.Calculate(Input([student], [caAlg, examAlg], [new(caAlg.Id, student, 4), new(examAlg.Id, student, 6)]));

        var mastery = Of(result, student, Algebra);
        Assert.Equal(10m, mastery.Earned);
        Assert.Equal(25m, mastery.Available);
        Assert.Equal(40.0m, mastery.Percent);
        Assert.Equal(2, mastery.AssessmentCount);
        Assert.Equal(MasteryLevel.Gap, mastery.Level);
        Assert.False(mastery.LimitedEvidence);
        Assert.Equal(["First term CA", "First term examination"], mastery.Evidence.Select(e => e.AssessmentTitle));
    }

    [Fact]
    public void Absences_are_left_out_not_counted_as_zero()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);
        var examAlg = Section(Exam, Algebra, 15); // absent: no score row

        var result = MasteryCalculator.Calculate(Input([student], [caAlg, examAlg], [new(caAlg.Id, student, 8)]));

        var mastery = Of(result, student, Algebra);
        Assert.Equal(80.0m, mastery.Percent);
        Assert.Equal(10m, mastery.Available);
        Assert.True(mastery.LimitedEvidence);
    }

    [Fact]
    public void A_real_zero_counts()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);
        var examAlg = Section(Exam, Algebra, 15);

        var result = MasteryCalculator.Calculate(Input([student], [caAlg, examAlg], [new(caAlg.Id, student, 0), new(examAlg.Id, student, 15)]));

        Assert.Equal(60.0m, Of(result, student, Algebra).Percent);
    }

    [Fact]
    public void Diagnostic_assessments_count_toward_mastery()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);
        var checkAlg = Section(Check, Algebra, 10);

        var result = MasteryCalculator.Calculate(Input([student], [caAlg, checkAlg], [new(caAlg.Id, student, 2), new(checkAlg.Id, student, 3)]));

        var mastery = Of(result, student, Algebra);
        Assert.Equal(25.0m, mastery.Percent);
        Assert.Contains(mastery.Evidence, e => e.Kind == AssessmentKind.Diagnostic);
    }

    [Theory]
    [InlineData("49.9", MasteryLevel.Gap)]
    [InlineData("50", MasteryLevel.Developing)]
    [InlineData("69.9", MasteryLevel.Developing)]
    [InlineData("70", MasteryLevel.Strength)]
    [InlineData("100", MasteryLevel.Strength)]
    [InlineData("0", MasteryLevel.Gap)]
    public void Levels_use_exact_boundaries(string percent, MasteryLevel expected) =>
        Assert.Equal(expected, MasteryCalculator.LevelFor(decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture), 50m));

    [Fact]
    public void The_school_threshold_moves_the_gap_line()
    {
        Assert.Equal(MasteryLevel.Developing, MasteryCalculator.LevelFor(45m, 40m));
        Assert.Equal(MasteryLevel.Gap, MasteryCalculator.LevelFor(55m, 60m));
    }

    [Fact]
    public void Percent_rounds_half_away_from_zero_to_one_decimal()
    {
        Assert.Equal(33.3m, MasteryCalculator.Percent(1, 3));
        Assert.Equal(66.7m, MasteryCalculator.Percent(2, 3));
        Assert.Equal(12.5m, MasteryCalculator.Percent(1, 8));
        Assert.Equal(0.1m, MasteryCalculator.Percent(1, 2000)); // 0.05 -> 0.1
    }

    [Fact]
    public void Single_assessment_evidence_is_marked_limited()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);

        var result = MasteryCalculator.Calculate(Input([student], [caAlg], [new(caAlg.Id, student, 3)]));

        var mastery = Of(result, student, Algebra);
        Assert.Equal(MasteryLevel.Gap, mastery.Level);
        Assert.True(mastery.LimitedEvidence);
        Assert.Equal(1, mastery.AssessmentCount);
    }

    [Fact]
    public void Question_marks_count_per_topic_and_one_assessment_stays_one_piece_of_evidence()
    {
        var student = Guid.NewGuid();
        MasterySection Q(MasteryTopic? topic, decimal max) => new(Guid.NewGuid(), Ca.Id, topic?.Id, max, true);
        MasterySection q1 = Q(Algebra, 5), q2 = Q(Algebra, 3), q3 = Q(Geometry, 2), q4 = Q(null, 4), q5 = Q(Algebra, 2);

        // q5 was left blank: it is left out, not counted as 0. q4 has no topic, so it says nothing about any topic.
        var result = MasteryCalculator.Calculate(Input([student], [q1, q2, q3, q4, q5], [new(q1.Id, student, 4), new(q2.Id, student, 1), new(q3.Id, student, 2), new(q4.Id, student, 0)]));

        var algebra = Of(result, student, Algebra);
        Assert.Equal((5m, 8m, 62.5m), (algebra.Earned, algebra.Available, algebra.Percent));
        Assert.Equal((1, 2), (algebra.AssessmentCount, algebra.QuestionCount));
        Assert.Equal(2, Assert.Single(algebra.Evidence).QuestionCount);
        Assert.True(algebra.LimitedEvidence);
        Assert.Equal(100m, Of(result, student, Geometry).Percent);
    }

    [Theory]
    [InlineData(1, 0, EvidenceConfidence.Low)] // one topic section
    [InlineData(1, 4, EvidenceConfidence.Low)]
    [InlineData(1, 5, EvidenceConfidence.Medium)]
    [InlineData(2, 0, EvidenceConfidence.Medium)]
    [InlineData(2, 7, EvidenceConfidence.Medium)]
    [InlineData(2, 8, EvidenceConfidence.High)]
    [InlineData(3, 0, EvidenceConfidence.High)]
    public void Confidence_grows_with_questions_and_assessments(int assessments, int questions, EvidenceConfidence expected) =>
        Assert.Equal(expected, MasteryCalculator.ConfidenceFor(assessments, questions));

    [Fact]
    public void A_topic_without_scores_has_no_data_not_zero()
    {
        var student = Guid.NewGuid();
        var caAlg = Section(Ca, Algebra, 10);

        var result = MasteryCalculator.Calculate(Input([student], [caAlg], [new(caAlg.Id, student, 3)]));

        var geometry = Of(result, student, Geometry);
        Assert.Null(geometry.Percent);
        Assert.Equal(MasteryLevel.NoData, geometry.Level);
        Assert.Null(result.TopicsWeakestFirst.Single(t => t.TopicId == Geometry.Id).AverageMastery);
    }

    [Fact]
    public void Without_topic_sections_the_result_is_not_enough_data()
    {
        var student = Guid.NewGuid();
        var whole = Section(Ca, null, 40); // a single untagged section

        var result = MasteryCalculator.Calculate(Input([student], [whole], [new(whole.Id, student, 10)]));

        Assert.False(result.EnoughData);
        Assert.Equal(MasteryCalculator.NoTopicSections, result.NotEnoughDataReason);
        Assert.Empty(result.Students);
    }

    [Fact]
    public void Topic_sections_without_any_scores_are_not_enough_data()
    {
        var result = MasteryCalculator.Calculate(Input([Guid.NewGuid()], [Section(Ca, Algebra, 10)], []));

        Assert.False(result.EnoughData);
        Assert.Equal(MasteryCalculator.NoScores, result.NotEnoughDataReason);
    }

    [Fact]
    public void Untagged_sections_are_ignored_when_tagged_ones_exist()
    {
        var student = Guid.NewGuid();
        var tagged = Section(Ca, Algebra, 10);
        var untagged = Section(Exam, null, 60);

        var result = MasteryCalculator.Calculate(Input([student], [tagged, untagged], [new(tagged.Id, student, 9), new(untagged.Id, student, 1)]));

        Assert.True(result.EnoughData);
        Assert.Equal(90.0m, Of(result, student, Algebra).Percent);
    }

    [Fact]
    public void Class_view_lists_the_weakest_topic_first_with_counts_below_threshold()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var num = Section(Ca, Number, 10);
        var alg = Section(Ca, Algebra, 10);
        var geo = Section(Ca, Geometry, 10);
        MasteryScore[] scores =
        [
            new(num.Id, a, 8), new(num.Id, b, 7), new(num.Id, c, 9),
            new(alg.Id, a, 2), new(alg.Id, b, 4), new(alg.Id, c, 9),
            new(geo.Id, a, 6), new(geo.Id, b, 6), // c absent in geometry
        ];

        var result = MasteryCalculator.Calculate(Input([a, b, c], [num, alg, geo], scores));

        Assert.Equal(["Algebra", "Geometry", "Number"], result.TopicsWeakestFirst.Select(t => t.Name));
        var algebra = result.TopicsWeakestFirst[0];
        Assert.Equal(50.0m, algebra.AverageMastery); // (20 + 40 + 90) / 3
        Assert.Equal(2, algebra.StudentsBelowThreshold);
        Assert.Equal(3, algebra.StudentsWithData);
        var geometry = result.TopicsWeakestFirst[1];
        Assert.Equal(2, geometry.StudentsWithData);
        Assert.Equal(0, geometry.StudentsBelowThreshold);
    }

    [Fact]
    public void Evidence_lists_each_scored_section_in_date_order()
    {
        var student = Guid.NewGuid();
        var examAlg = Section(Exam, Algebra, 15);
        var caAlg = Section(Ca, Algebra, 10);
        var checkAlg = Section(Check, Algebra, 5);

        var result = MasteryCalculator.Calculate(Input([student], [examAlg, caAlg, checkAlg],
            [new(examAlg.Id, student, 6), new(caAlg.Id, student, 4), new(checkAlg.Id, student, 1)]));

        var evidence = Of(result, student, Algebra).Evidence;
        Assert.Equal([Ca.Id, Check.Id, Exam.Id], evidence.Select(e => e.AssessmentId));
        Assert.Equal([(4m, 10m), (1m, 5m), (6m, 15m)], evidence.Select(e => (e.Score, e.MaxScore)));
        Assert.Equal(3, Of(result, student, Algebra).AssessmentCount);
    }

    [Fact]
    public void Decimal_scores_stay_exact()
    {
        var student = Guid.NewGuid();
        var s1 = Section(Ca, Algebra, 10);
        var s2 = Section(Exam, Algebra, 10);

        var result = MasteryCalculator.Calculate(Input([student], [s1, s2], [new(s1.Id, student, 0.1m), new(s2.Id, student, 0.2m)]));

        Assert.Equal(0.3m, Of(result, student, Algebra).Earned);
        Assert.Equal(1.5m, Of(result, student, Algebra).Percent);
    }
}
