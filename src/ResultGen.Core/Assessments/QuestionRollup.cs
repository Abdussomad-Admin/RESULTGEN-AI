using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Results;

namespace ResultGen.Core.Assessments;

/// <summary>
/// Keeps an assessment's topic sections and section scores equal to its questions. Results, reassessments and older
/// pages read sections, so their totals follow from the question marks without a second way to add up (ADR-0017).
/// A section score exists only when every question of that topic has a mark: the same "blank means missing" rule as
/// ResultCalculator.ComponentScore.
/// </summary>
public static class QuestionRollup
{
    internal static decimal? SectionScore(IEnumerable<Guid> questionIds, IReadOnlyDictionary<Guid, decimal> marks) =>
        ResultCalculator.ComponentScore(questionIds.Select(id => marks.TryGetValue(id, out var mark) ? mark : (decimal?)null).ToList());

    /// <summary>One section per topic (and one for questions without a topic), reusing existing sections. Does not save.
    /// <paramref name="questions"/> is the new list, with each question's topic.</summary>
    public static async Task SyncAsync(IResultGenDbContext db, Guid assessmentId, IReadOnlyList<(AssessmentQuestion Question, Guid? TopicId)> questions,
        Guid? userId, DateTimeOffset now, CancellationToken ct)
    {
        var sections = await db.AssessmentSections.Where(s => s.AssessmentId == assessmentId).ToListAsync(ct);
        var nextOrder = sections.Select(s => s.Order).DefaultIfEmpty(-1).Max() + 1;
        var groups = questions.OrderBy(q => q.Question.Number).GroupBy(q => q.TopicId).ToList();
        var kept = new List<(AssessmentSection Section, List<Guid> Questions)>();
        foreach (var group in groups)
        {
            var section = sections.FirstOrDefault(s => s.TopicId == group.Key && kept.All(k => k.Section != s));
            if (section is null)
            {
                section = new AssessmentSection { AssessmentId = assessmentId, TopicId = group.Key, Order = nextOrder++ };
                db.AssessmentSections.Add(section);
            }

            section.MaxScore = group.Sum(q => q.Question.MaxMark);
            kept.Add((section, group.Select(q => q.Question.Id).ToList()));
        }

        var removed = sections.Where(s => kept.All(k => k.Section != s)).ToList();
        var removedIds = removed.Select(s => s.Id).ToList();
        db.SectionScores.RemoveRange(await db.SectionScores.Where(s => removedIds.Contains(s.SectionId)).ToListAsync(ct));
        db.AssessmentSections.RemoveRange(removed);

        var questionIds = questions.Select(q => q.Question.Id).ToList();
        var marks = (await db.StudentAnswers.AsNoTracking().Where(a => questionIds.Contains(a.QuestionId)).Select(a => new { a.StudentId, a.QuestionId, a.Mark }).ToListAsync(ct))
            .GroupBy(a => a.StudentId).ToDictionary(g => g.Key, g => g.ToDictionary(a => a.QuestionId, a => a.Mark));
        await SaveScoresAsync(db, kept, marks, userId, now, ct);
    }

    /// <summary>Recalculates the section scores of the given students from their marks. Does not save.</summary>
    internal static async Task SaveScoresAsync(IResultGenDbContext db, IReadOnlyList<(AssessmentSection Section, List<Guid> Questions)> sections,
        IReadOnlyDictionary<Guid, Dictionary<Guid, decimal>> marksByStudent, Guid? userId, DateTimeOffset now, CancellationToken ct)
    {
        var sectionIds = sections.Select(s => s.Section.Id).ToList();
        var studentIds = marksByStudent.Keys.ToList();
        var existing = await db.SectionScores.Where(s => sectionIds.Contains(s.SectionId) && studentIds.Contains(s.StudentId))
            .ToDictionaryAsync(s => (s.StudentId, s.SectionId), ct);
        foreach (var (studentId, marks) in marksByStudent)
        {
            foreach (var (section, questions) in sections)
            {
                var score = SectionScore(questions, marks);
                existing.TryGetValue((studentId, section.Id), out var row);
                if (score is null)
                {
                    if (row is not null) db.SectionScores.Remove(row);
                }
                else if (row is null)
                {
                    db.SectionScores.Add(new SectionScore { SectionId = section.Id, StudentId = studentId, Score = score.Value, UpdatedAt = now, UpdatedByUserId = userId });
                }
                else if (row.Score != score.Value)
                {
                    row.Score = score.Value;
                    row.UpdatedAt = now;
                    row.UpdatedByUserId = userId;
                }
            }
        }
    }
}
