using ResultGen.Core.Results;

namespace ResultGen.UnitTests;

/// <summary>Rules R1 to R6 of the Day 3 plan, one behaviour per test.</summary>
public sealed class ResultCalculatorTests
{
    private static readonly IReadOnlyList<CalcBand> Bands =
        GradingService.DefaultBands.Select(b => new CalcBand(b.MinScore, b.Grade, b.Remark)).ToList();

    private static readonly CalcComponent Ca = new(Guid.NewGuid(), "CA", "Continuous Assessment", 40);
    private static readonly CalcComponent Exam = new(Guid.NewGuid(), "EXAM", "Examination", 60);
    private static readonly CalcSubject Maths = new(Guid.NewGuid(), "Mathematics", "MTH");
    private static readonly CalcSubject English = new(Guid.NewGuid(), "English Language", "ENG");

    private static CalcStudent Student(string name) => new(Guid.NewGuid(), $"ADM-{name}", name);

    // ---- R2 grade boundaries ----

    [Theory]
    [InlineData("0", "F")]
    [InlineData("39.99", "F")]
    [InlineData("40", "E")]
    [InlineData("44.99", "E")]
    [InlineData("45", "D")]
    [InlineData("49.5", "D")]
    [InlineData("50", "C")]
    [InlineData("59.99", "C")]
    [InlineData("60", "B")]
    [InlineData("69.5", "B")]
    [InlineData("69.99", "B")]
    [InlineData("70", "A")]
    [InlineData("100", "A")]
    public void Grade_boundaries_are_exact(string total, string expected)
    {
        Assert.Equal(expected, ResultCalculator.GradeFor(decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture), Bands)?.Grade);
    }

    [Fact]
    public void Grade_carries_the_band_remark()
    {
        Assert.Equal("Very Good", ResultCalculator.GradeFor(65m, Bands)?.Remark);
    }

    [Fact]
    public void Grade_works_whatever_order_the_bands_are_in()
    {
        var shuffled = Bands.Reverse().ToList();

        Assert.Equal("C", ResultCalculator.GradeFor(55m, shuffled)?.Grade);
    }

    // ---- component scores from sections ----

    [Fact]
    public void Component_score_is_the_sum_of_its_sections()
    {
        Assert.Equal(27.5m, ResultCalculator.ComponentScore([10m, 8.5m, 9m]));
    }

    [Fact]
    public void Component_with_a_blank_section_is_missing()
    {
        Assert.Null(ResultCalculator.ComponentScore([10m, null, 9m]));
    }

    [Fact]
    public void Component_with_zero_scores_is_a_real_zero()
    {
        Assert.Equal(0m, ResultCalculator.ComponentScore([0m, 0m]));
    }

    [Fact]
    public void Component_without_sections_is_missing()
    {
        Assert.Null(ResultCalculator.ComponentScore([]));
    }

    // ---- R1, R4, R5 ----

    [Fact]
    public void Subject_total_adds_components_and_is_graded()
    {
        var ada = Student("Ada");
        var result = Calculate([Maths], [ada], (ada, Maths, Ca, 32.5m), (ada, Maths, Exam, 37.5m));

        var subject = result.Students.Single().Subjects.Single();
        Assert.Equal(70m, subject.Total);
        Assert.Equal("A", subject.Grade);
        Assert.False(subject.IsIncomplete);
        Assert.Equal([32.5m, 37.5m], subject.ComponentScores);
    }

    [Fact]
    public void Missing_component_makes_the_subject_incomplete_and_ungraded()
    {
        var ada = Student("Ada");
        var result = Calculate([Maths], [ada], (ada, Maths, Ca, 30m), (ada, Maths, Exam, null));

        var subject = result.Students.Single().Subjects.Single();
        Assert.True(subject.IsIncomplete);
        Assert.Null(subject.Total);
        Assert.Null(subject.Grade);
        Assert.Null(subject.Position);
        Assert.Equal([30m, null], subject.ComponentScores);
    }

    [Fact]
    public void Component_with_no_score_row_at_all_counts_as_missing()
    {
        var ada = Student("Ada");
        var result = Calculate([Maths], [ada], (ada, Maths, Ca, 30m));

        Assert.True(result.Students.Single().Subjects.Single().IsIncomplete);
    }

    [Fact]
    public void Zero_total_is_complete_and_graded_F()
    {
        var ada = Student("Ada");
        var result = Calculate([Maths], [ada], (ada, Maths, Ca, 0m), (ada, Maths, Exam, 0m));

        var subject = result.Students.Single().Subjects.Single();
        Assert.False(subject.IsIncomplete);
        Assert.Equal(0m, subject.Total);
        Assert.Equal("F", subject.Grade);
    }

    [Fact]
    public void Average_leaves_out_incomplete_subjects()
    {
        var ada = Student("Ada");
        var result = Calculate([Maths, English], [ada],
            (ada, Maths, Ca, 30m), (ada, Maths, Exam, 50m),   // 80
            (ada, English, Ca, 30m), (ada, English, Exam, null)); // incomplete

        var student = result.Students.Single();
        Assert.Equal(80m, student.Average);
        Assert.Equal(80m, student.GrandTotal);
        Assert.Equal(1, student.SubjectsCompleted);
        Assert.Equal(1, student.SubjectsIncomplete);
    }

    [Fact]
    public void Average_is_rounded_to_two_places_half_away_from_zero()
    {
        var ada = Student("Ada");
        var physics = new CalcSubject(Guid.NewGuid(), "Physics", "PHY");
        // 70 + 70 + 70.01 = 210.01, / 3 = 70.00333 -> 70.00; 70 + 70.01 = 140.01 / 2 = 70.005 -> 70.01
        var result = Calculate([Maths, English], [ada],
            (ada, Maths, Ca, 30m), (ada, Maths, Exam, 40m),
            (ada, English, Ca, 30m), (ada, English, Exam, 40.01m));
        var three = Calculate([Maths, English, physics], [ada],
            (ada, Maths, Ca, 30m), (ada, Maths, Exam, 40m),
            (ada, English, Ca, 30m), (ada, English, Exam, 40m),
            (ada, physics, Ca, 30m), (ada, physics, Exam, 40.01m));

        Assert.Equal(70.01m, result.Students.Single().Average);
        Assert.Equal(70.00m, three.Students.Single().Average);
    }

    [Fact]
    public void Decimal_arithmetic_has_no_floating_point_drift()
    {
        var ada = Student("Ada");
        // With double, 0.1 + 0.2 is 0.30000000000000004. Decimal keeps base-10 values exact.
        var result = Calculate([Maths], [ada], (ada, Maths, Ca, 0.1m), (ada, Maths, Exam, 0.2m));

        Assert.Equal(0.3m, result.Students.Single().Subjects.Single().Total);
    }

    // ---- R6 positions ----

    [Fact]
    public void Competition_ranking_shares_ties_and_skips_the_next_position()
    {
        var positions = ResultCalculator.CompetitionRank([90m, 80m, 80m, 70m]);

        Assert.Equal([1, 2, 2, 4], positions);
    }

    [Fact]
    public void Competition_ranking_keeps_input_order_and_skips_unranked()
    {
        var positions = ResultCalculator.CompetitionRank([70m, null, 90m, 80m, 90m]);

        Assert.Equal([4, null, 1, 3, 1], positions);
    }

    [Fact]
    public void Competition_ranking_of_all_ties_is_all_first()
    {
        Assert.Equal([1, 1, 1], ResultCalculator.CompetitionRank([50m, 50m, 50m]));
    }

    [Fact]
    public void Competition_ranking_of_nothing_is_empty()
    {
        Assert.Empty(ResultCalculator.CompetitionRank([]));
    }

    [Fact]
    public void Class_positions_use_the_average_and_share_ties()
    {
        var a = Student("A");
        var b = Student("B");
        var c = Student("C");
        var d = Student("D");
        var result = Calculate([Maths], [a, b, c, d],
            (a, Maths, Ca, 30m), (a, Maths, Exam, 50m), // 80
            (b, Maths, Ca, 30m), (b, Maths, Exam, 60m), // 90
            (c, Maths, Ca, 40m), (c, Maths, Exam, 40m), // 80
            (d, Maths, Ca, 20m), (d, Maths, Exam, 30m)); // 50

        Assert.Equal([2, 1, 2, 4], result.Students.Select(s => s.Position));
        Assert.Equal([2, 1, 2, 4], result.Students.Select(s => s.Subjects.Single().Position));
        Assert.Equal(4, result.RankedCount);
    }

    [Fact]
    public void Student_with_no_complete_subject_is_not_ranked()
    {
        var a = Student("A");
        var b = Student("B");
        var result = Calculate([Maths], [a, b],
            (a, Maths, Ca, 30m), (a, Maths, Exam, 50m),
            (b, Maths, Ca, 30m));

        var unranked = result.Students[1];
        Assert.Null(unranked.Average);
        Assert.Null(unranked.Position);
        Assert.Equal(1, result.Students[0].Position);
        Assert.Equal(1, result.RankedCount);
        Assert.Equal(1, result.Students[0].Subjects.Single().RankedCount);
    }

    [Fact]
    public void Subject_positions_are_per_subject()
    {
        var a = Student("A");
        var b = Student("B");
        var result = Calculate([Maths, English], [a, b],
            (a, Maths, Ca, 40m), (a, Maths, Exam, 60m),     // Maths 100
            (a, English, Ca, 10m), (a, English, Exam, 10m), // English 20
            (b, Maths, Ca, 10m), (b, Maths, Exam, 10m),     // Maths 20
            (b, English, Ca, 40m), (b, English, Exam, 50m)); // English 90

        Assert.Equal(1, result.Students[0].Subjects[0].Position);
        Assert.Equal(2, result.Students[0].Subjects[1].Position);
        Assert.Equal(2, result.Students[1].Subjects[0].Position);
        Assert.Equal(1, result.Students[1].Subjects[1].Position);
    }

    [Fact]
    public void Ties_are_judged_on_the_rounded_average_people_see()
    {
        var a = Student("A");
        var b = Student("B");
        var physics = new CalcSubject(Guid.NewGuid(), "Physics", "PHY");
        // A: (70 + 70 + 70.01) / 3 = 70.0033 -> 70.00. B: 70.00. Both shown as 70.00, so both are 1st.
        var result = Calculate([Maths, English, physics], [a, b],
            (a, Maths, Ca, 30m), (a, Maths, Exam, 40m), (a, English, Ca, 30m), (a, English, Exam, 40m),
            (a, physics, Ca, 30m), (a, physics, Exam, 40.01m),
            (b, Maths, Ca, 30m), (b, Maths, Exam, 40m), (b, English, Ca, 30m), (b, English, Exam, 40m),
            (b, physics, Ca, 30m), (b, physics, Exam, 40m));

        Assert.Equal([1, 1], result.Students.Select(s => s.Position));
    }

    private static ClassResult Calculate(
        IReadOnlyList<CalcSubject> subjects,
        IReadOnlyList<CalcStudent> students,
        params (CalcStudent Student, CalcSubject Subject, CalcComponent Component, decimal? Score)[] scores) =>
        ResultCalculator.Calculate(new ClassResultInput(
            [Ca, Exam], subjects, students, Bands,
            scores.Select(s => new CalcScore(s.Student.Id, s.Subject.Id, s.Component.Id, s.Score)).ToList()));
}
