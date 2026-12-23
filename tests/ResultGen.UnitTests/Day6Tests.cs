using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;
using ResultGen.Core.Interventions;

namespace ResultGen.UnitTests;

public sealed class InterventionStartDateTests
{
    [Fact]
    public void The_default_start_is_today_during_the_term_and_the_last_day_after_it()
    {
        var end = new DateOnly(2026, 12, 18);
        Assert.Equal(new DateOnly(2026, 12, 1), InterventionTrackingService.DefaultStart(end, new DateOnly(2026, 12, 1)));
        Assert.Equal(end, InterventionTrackingService.DefaultStart(end, end));
        Assert.Equal(end, InterventionTrackingService.DefaultStart(end, new DateOnly(2026, 12, 23)));
        Assert.Equal(new DateOnly(2026, 12, 23), InterventionTrackingService.DefaultStart(null, new DateOnly(2026, 12, 23)));
    }

    [Fact]
    public void The_baseline_uses_only_assessments_dated_before_the_start()
    {
        var topic = Guid.NewGuid();
        var student = Guid.NewGuid();
        MasteryAssessment ca = new(Guid.NewGuid(), "CA", AssessmentKind.TermComponent, new DateOnly(2026, 10, 30));
        MasteryAssessment check = new(Guid.NewGuid(), "Check", AssessmentKind.Diagnostic, new DateOnly(2026, 12, 17));
        MasteryAssessment undated = new(Guid.NewGuid(), "Old", AssessmentKind.TermComponent, null);
        MasterySection s1 = new(Guid.NewGuid(), ca.Id, topic, 10m);
        MasterySection s2 = new(Guid.NewGuid(), check.Id, topic, 10m);
        MasterySection s3 = new(Guid.NewGuid(), undated.Id, topic, 10m);
        var input = new MasteryInput([new MasteryTopic(topic, "Algebra", 1)], [student], [ca, check, undated], [s1, s2, s3],
            [new(s1.Id, student, 2m), new(s2.Id, student, 9m), new(s3.Id, student, 4m)], 50m);

        var before = InterventionTrackingService.BeforeStart(input, new DateOnly(2026, 12, 11));

        Assert.Equal([ca.Id, undated.Id], before.Assessments.Select(a => a.Id));
        Assert.DoesNotContain(before.Sections, s => s.Id == s2.Id);
        Assert.DoesNotContain(before.Scores, s => s.SectionId == s2.Id);
        var mastery = MasteryCalculator.Calculate(before).Students.Single().Topics.Single();
        Assert.Equal(30m, mastery.Percent); // (2 + 4) / 20, without the later 9/10
    }
}

public sealed class AiBudgetTests
{
    [Fact]
    public void Background_jobs_get_the_longer_budget()
    {
        var settings = new AiSettings("gemma", TimeoutSeconds: 20, FallbackModel: "flash", FallbackTimeoutSeconds: 25);
        Assert.Equal(new AiBudget(20, 25), settings.Interactive);
        Assert.Equal(new AiBudget(30, 60), settings.Background);
    }
}
