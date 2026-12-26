using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Assessments;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// One fictional check-up marked question by question (Greenfield, JSS 2A Basic Science), so the demo can show question
/// marks feeding topic mastery. It is a diagnostic check, so term results do not change. Each mark follows the
/// student's own level in that topic. One question has no topic yet, for a teacher to map. Added once.
/// </summary>
internal static class QuestionSeed
{
    private static readonly (string? Topic, decimal Max, string Text)[] Questions =
    [
        ("Living Things", 2, "Name two things that all living things do."),
        ("Living Things", 2, "Give one difference between a plant cell and an animal cell."),
        ("Matter", 2, "What happens to the particles of a solid when it melts?"),
        ("Matter", 2, "Name one change of state that needs cooling."),
        ("Matter", 2, "Is dissolving salt in water a physical or a chemical change? Explain."),
        ("Energy", 2, "Name the energy change in a torch."),
        ("Energy", 2, "Give two sources of renewable energy."),
        ("Energy", 2, "Why does a metal spoon feel colder than a wooden one?"),
        ("Earth and Space", 2, "What causes day and night?"),
        (null, 2, "Why do we see different shapes of the moon during a month?"),
    ];

    internal static async Task SeedAsync(ResultGenDbContext db, int randomSeed, ILogger logger, CancellationToken ct)
    {
        if (await db.AssessmentQuestions.AnyAsync(ct)) return;
        var term = await db.Terms.Where(t => t.IsCurrent && t.AcademicSession!.IsCurrent).FirstOrDefaultAsync(ct);
        var schoolClass = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Name == "JSS 2A", ct);
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "BSC", ct);
        if (term is null || schoolClass is null || subject is null) return;
        var topics = await db.Topics.Where(t => t.SubjectId == subject.Id).ToDictionaryAsync(t => t.Name, t => t.Id, ct);
        if (Questions.Any(q => q.Topic is not null && !topics.ContainsKey(q.Topic))) return;

        var levels = (await db.SectionScores.Where(s => s.Section!.TopicId != null && s.Section.Assessment!.SubjectId == subject.Id && s.Section.Assessment.SchoolClassId == schoolClass.Id)
                .Select(s => new { s.StudentId, s.Section!.TopicId, s.Score, s.Section.MaxScore }).ToListAsync(ct))
            .GroupBy(s => (s.StudentId, s.TopicId)).ToDictionary(g => g.Key, g => (double)(g.Sum(s => s.Score) / g.Sum(s => s.MaxScore)));
        var students = await db.Enrollments.Where(e => e.SchoolClassId == schoolClass.Id && e.AcademicSessionId == term.AcademicSessionId)
            .OrderBy(e => e.Student!.AdmissionNumber).Select(e => e.StudentId).ToListAsync(ct);

        var assessment = new Assessment
        {
            TermId = term.Id, SchoolClassId = schoolClass.Id, SubjectId = subject.Id, Kind = AssessmentKind.Diagnostic,
            Title = "Science check, marked by question", Date = new DateOnly(2026, 12, 16), MaxScore = Questions.Sum(q => q.Max), Status = AssessmentStatus.Open,
        };
        db.Assessments.Add(assessment);
        var random = new Random(randomSeed + 9);
        var saved = new List<(AssessmentQuestion Question, Guid? TopicId)>();
        for (var i = 0; i < Questions.Length; i++)
        {
            var (topic, max, text) = Questions[i];
            var question = new AssessmentQuestion { AssessmentId = assessment.Id, Number = i + 1, MaxMark = max, Text = text };
            db.AssessmentQuestions.Add(question);
            Guid? topicId = topic is null ? null : topics[topic];
            if (topicId is { } id) db.QuestionTopicMappings.Add(new QuestionTopicMapping { QuestionId = question.Id, TopicId = id });
            saved.Add((question, topicId));
            foreach (var student in students.SkipLast(1)) // the last student was absent
            {
                var level = levels.GetValueOrDefault((student, topicId ?? topics["Earth and Space"]), 0.5) + (random.NextDouble() - 0.5) * 0.5;
                db.StudentAnswers.Add(new StudentAnswer { QuestionId = question.Id, StudentId = student, Mark = Math.Round((decimal)Math.Clamp(level, 0, 1) * max * 2) / 2 });
            }
        }

        // One transaction: the sections are derived from the saved marks.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        await QuestionRollup.SyncAsync(db, assessment.Id, saved, null, DateTimeOffset.UtcNow, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Seed: fictional science check with {Count} questions.", Questions.Length);
    }
}
