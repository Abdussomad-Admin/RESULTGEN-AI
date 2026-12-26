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
}
