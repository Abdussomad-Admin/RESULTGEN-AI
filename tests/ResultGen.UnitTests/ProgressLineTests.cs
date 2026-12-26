using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;

namespace ResultGen.UnitTests;

public sealed class ProgressLineTests
{
    [Fact]
    public void Points_are_in_date_order_as_percentages_and_an_absence_is_left_out()
    {
        Guid me = Guid.NewGuid(), other = Guid.NewGuid(), algebra = Guid.NewGuid(), number = Guid.NewGuid();
        MasteryAssessment exam = new(Guid.NewGuid(), "Exam", AssessmentKind.TermComponent, new DateOnly(2026, 12, 10)),
            ca = new(Guid.NewGuid(), "CA", AssessmentKind.TermComponent, new DateOnly(2026, 10, 30)),
            missed = new(Guid.NewGuid(), "Missed", AssessmentKind.Diagnostic, new DateOnly(2026, 11, 1));
        MasterySection e = new(Guid.NewGuid(), exam.Id, algebra, 60), c1 = new(Guid.NewGuid(), ca.Id, algebra, 20),
            c2 = new(Guid.NewGuid(), ca.Id, number, 20), m1 = new(Guid.NewGuid(), missed.Id, algebra, 5), m2 = new(Guid.NewGuid(), missed.Id, number, 5);
        var input = new MasteryInput([new(number, "Number", 0), new(algebra, "Algebra", 1)], [me, other], [exam, ca, missed], [e, c1, c2, m1, m2],
            [new(e.Id, me, 45), new(c1.Id, me, 5), new(c2.Id, me, 15), new(m1.Id, me, 5), new(e.Id, other, 60)], 50);

        var line = ProgressLine.For(input, me);

        Assert.Equal([("CA", 50m), ("Exam", 75m)], line.Select(p => (p.Title, p.Percent)));
        Assert.Equal(["Algebra", "Number"], line[0].Topics);
    }

    [Theory]
    [InlineData(true, 30, 40)]
    [InlineData(true, 30, 60, 45)]
    [InlineData(false, 30, 40, 50)] // recovered in the latest test (50 is the threshold, not under it)
    [InlineData(false, 30)]         // once is not repeated
    [InlineData(false, 80, 30)]
    public void A_weakness_is_repeated_only_when_it_happened_twice_and_is_still_there(bool flagged, params int[] percents)
    {
        Guid me = Guid.NewGuid(), algebra = Guid.NewGuid();
        // One term per test: the same rule has to hold over terms and sessions, in date order whatever order they are loaded in.
        var terms = percents.Select((p, i) =>
        {
            MasteryAssessment test = new(Guid.NewGuid(), $"Test {i}", AssessmentKind.TermComponent, new DateOnly(2026, 1 + i, 1));
            MasterySection part = new(Guid.NewGuid(), test.Id, algebra, 100);
            return new MasteryInput([new(algebra, "Algebra", 0)], [me], [test], [part], [new(part.Id, me, p)], 50);
        }).Reverse().ToList();

        var found = RepeatedWeaknesses.For(terms, me);

        if (!flagged) Assert.Empty(found);
        else Assert.Equal(percents.Select(p => (decimal)p), Assert.Single(found).Percents);
    }
}
