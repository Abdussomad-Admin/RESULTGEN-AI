using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;
using ResultGen.Core.Interventions;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// Day 5 demo data for Greenfield (the tenant must already be set): one FICTIONAL JSS 2A Algebra intervention for
/// the students below the gap threshold, started after the First term exam, and a Diagnostic reassessment with a
/// realistic, mixed result: most students improve, one stays about the same and one declines. Baselines are
/// computed from the CA and Exam scores exactly as the app does. Idempotent: skipped when the school already has
/// an intervention.
/// </summary>
public static class InterventionSeed
{
    public const string Title = "Algebra catch-up group (fictional demo)";
    public const string ReassessmentTitle = "Algebra reassessment (fictional demo)";
    public static readonly DateOnly StartDate = new(2026, 12, 11);
    public static readonly DateOnly ReassessmentDate = new(2026, 12, 17);
    public const decimal ReassessmentMax = 20m;

    internal static async Task SeedAsync(ResultGenDbContext db, Guid? teacherUserId, ILogger logger, CancellationToken ct)
    {
        if (await db.Interventions.AnyAsync(ct)) return;

        var term = await db.Terms.Where(t => t.IsCurrent && t.AcademicSession!.IsCurrent).FirstOrDefaultAsync(ct);
        var schoolClass = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Name == "JSS 2A", ct);
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "MTH", ct);
        var algebra = subject is null ? null : await db.Topics.FirstOrDefaultAsync(t => t.SubjectId == subject.Id && t.Name == "Algebra", ct);
        if (term is null || schoolClass is null || subject is null || algebra is null) return;

        var students = await db.Enrollments.Where(e => e.SchoolClassId == schoolClass.Id && e.AcademicSessionId == term.AcademicSessionId)
            .Select(e => e.StudentId).ToListAsync(ct);
        var topics = await db.Topics.Where(t => t.SubjectId == subject.Id).Select(t => new MasteryTopic(t.Id, t.Name, t.Order)).ToListAsync(ct);
        var assessments = await db.Assessments.Where(a => a.TermId == term.Id && a.SchoolClassId == schoolClass.Id && a.SubjectId == subject.Id)
            .Select(a => new MasteryAssessment(a.Id, a.Title, a.Kind, a.Date)).ToListAsync(ct);
        var assessmentIds = assessments.Select(a => a.Id).ToList();
        var sections = await db.AssessmentSections.Where(s => assessmentIds.Contains(s.AssessmentId))
            .Select(s => new MasterySection(s.Id, s.AssessmentId, s.TopicId, s.MaxScore)).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToList();
        var scores = await db.SectionScores.Where(s => sectionIds.Contains(s.SectionId))
            .Select(s => new MasteryScore(s.SectionId, s.StudentId, s.Score)).ToListAsync(ct);
        var threshold = await db.Schools.Select(s => s.GapThreshold).FirstAsync(ct);

        var mastery = MasteryCalculator.Calculate(new MasteryInput(topics, students, assessments, sections, scores, threshold));
        var weak = mastery.Students
            .Select(s => (s.StudentId, Topic: s.Topics.Single(t => t.TopicId == algebra.Id)))
            .Where(x => x.Topic.Level == MasteryLevel.Gap)
            .OrderBy(x => x.Topic.Percent).ToList();
        if (weak.Count < 3) return;

        var intervention = new Intervention
        {
            TermId = term.Id, SchoolClassId = schoolClass.Id, SubjectId = subject.Id, TopicId = algebra.Id, Title = Title,
            Description = "FICTIONAL DEMO DATA. Small-group sessions three times a week: substitution with numbers first, " +
                          "collecting like terms, then one-step equations. Reassess with a 20-mark Algebra check.",
            StartDate = StartDate, EndDate = ReassessmentDate, Status = InterventionStatus.Active,
            CreatedByUserId = teacherUserId, CreatedAt = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero),
        };
        db.Interventions.Add(intervention);

        var reassessment = new Assessment
        {
            TermId = term.Id, SchoolClassId = schoolClass.Id, SubjectId = subject.Id, Kind = AssessmentKind.Diagnostic,
            Title = ReassessmentTitle, Date = ReassessmentDate, MaxScore = ReassessmentMax, Status = AssessmentStatus.Open,
        };
        db.Assessments.Add(reassessment);
        var section = new AssessmentSection { AssessmentId = reassessment.Id, TopicId = algebra.Id, MaxScore = ReassessmentMax, Order = 0 };
        db.AssessmentSections.Add(section);

        // Mixed outcome: improvements of +22, +18, +14 ... points (at least +8), then one about the same (+2) and one decline (-8).
        for (var i = 0; i < weak.Count; i++)
        {
            var (studentId, topic) = weak[i];
            intervention.Students.Add(new InterventionStudent
            {
                InterventionId = intervention.Id, StudentId = studentId, BaselinePercent = topic.Percent, BaselineAssessmentCount = topic.AssessmentCount,
            });
            var change = i == weak.Count - 1 ? -8m : i == weak.Count - 2 ? 2m : Math.Max(8m, 22m - 4m * i);
            var percent = Math.Clamp(topic.Percent!.Value + change, 0m, 100m);
            db.SectionScores.Add(new SectionScore
            {
                SectionId = section.Id, StudentId = studentId,
                Score = Math.Round(percent / 100m * ReassessmentMax * 2, MidpointRounding.AwayFromZero) / 2,
            });
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed: fictional Algebra intervention with {Count} students and a reassessment.", weak.Count);
    }
}
