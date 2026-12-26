using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

public sealed record QuestionDto(Guid Id, int Number, decimal MaxMark, string? Text, Guid? TopicId, string? TopicName, MappingSource? Source);

/// <param name="HasMarks">Marks were entered: topics and texts can still change, the number of questions and their marks cannot.</param>
public sealed record QuestionSetDto(AssessmentSummaryDto Assessment, bool HasMarks, bool CanEdit, string? WhyNot, IReadOnlyList<QuestionDto> Questions);

public sealed record QuestionInput(decimal MaxMark, string? Text, Guid? TopicId);

/// <summary>The whole list, in order: question numbers are 1, 2, 3 ... An empty list goes back to marking by topic section.</summary>
public sealed record SaveQuestionsRequest(IReadOnlyList<QuestionInput>? Questions);

/// <summary>Questions of an assessment and the topic each one tests. Same access as entering its scores.</summary>
public sealed class QuestionService(IResultGenDbContext db, ITenantContext tenant, AssessmentService assessments, TimeProvider clock)
{
    public const int MaxQuestions = 100;

    public async Task<QuestionSetDto> GetAsync(Guid assessmentId, CancellationToken ct)
    {
        var summary = (await assessments.GetAsync(assessmentId, ct)).Assessment;
        var questions = await db.AssessmentQuestions.AsNoTracking().Where(q => q.AssessmentId == assessmentId).OrderBy(q => q.Number)
            .Select(q => new QuestionDto(q.Id, q.Number, q.MaxMark, q.Text, q.Mapping == null ? null : q.Mapping.TopicId,
                q.Mapping == null ? null : q.Mapping.Topic!.Name, q.Mapping == null ? null : q.Mapping.Source)).ToListAsync(ct);
        var whyNot = await WhyNotEditableAsync(assessmentId, questions.Count > 0, ct);
        return new QuestionSetDto(summary, await HasMarksAsync(assessmentId, ct), whyNot is null, whyNot, questions);
    }

    public async Task<QuestionSetDto> SaveAsync(Guid assessmentId, SaveQuestionsRequest request, CancellationToken ct)
    {
        var assessment = await LoadAsync(assessmentId, ct);
        var existing = await db.AssessmentQuestions.Include(q => q.Mapping).Where(q => q.AssessmentId == assessmentId).OrderBy(q => q.Number).ToListAsync(ct);
        if (await WhyNotEditableAsync(assessmentId, existing.Count > 0, ct) is { } reason) throw new ConflictException(reason);

        var input = request.Questions ?? [];
        var hasMarks = await HasMarksAsync(assessmentId, ct);
        await ValidateAsync(assessment, input, ct);
        if (hasMarks && !input.Select(q => q.MaxMark).SequenceEqual(existing.Select(q => q.MaxMark)))
            throw new ConflictException("Marks have been entered, so the number of questions and their marks can no longer change. Topics and texts still can.");

        var saved = new List<(AssessmentQuestion, Guid?)>();
        for (var i = 0; i < input.Count; i++)
        {
            var question = i < existing.Count ? existing[i] : new AssessmentQuestion { AssessmentId = assessmentId, Number = i + 1 };
            if (i >= existing.Count) db.AssessmentQuestions.Add(question);
            question.MaxMark = input[i].MaxMark;
            question.Text = string.IsNullOrWhiteSpace(input[i].Text) ? null : input[i].Text!.Trim();
            Map(question, input[i].TopicId, MappingSource.Manual);
            saved.Add((question, input[i].TopicId));
        }

        db.AssessmentQuestions.RemoveRange(existing.Skip(input.Count));
        // With no questions left, the sections stay as they are and marks are entered per section again.
        if (saved.Count > 0) await QuestionRollup.SyncAsync(db, assessmentId, saved, tenant.UserId, clock.GetUtcNow(), ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.questions-saved", nameof(Assessment), assessmentId,
            new { questions = saved.Count, mapped = input.Count(q => q.TopicId is not null) }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(assessmentId, ct);
    }

    /// <summary>A person accepts the agent's topic for one question that has none yet (from an AI run).</summary>
    internal async Task AcceptTopicAsync(Guid questionId, Guid topicId, CancellationToken ct)
    {
        var assessmentId = await db.AssessmentQuestions.Where(q => q.Id == questionId).Select(q => (Guid?)q.AssessmentId).FirstOrDefaultAsync(ct)
            ?? throw new ConflictException("This question was changed after the run. Start a new check.");
        await LoadAsync(assessmentId, ct);
        if (await WhyNotEditableAsync(assessmentId, true, ct) is { } reason) throw new ConflictException(reason);
        var questions = await db.AssessmentQuestions.Include(q => q.Mapping).Where(q => q.AssessmentId == assessmentId).ToListAsync(ct);
        var question = questions.Single(q => q.Id == questionId);
        if (question.Mapping is not null) throw new ConflictException("This question already has a topic.");
        Map(question, topicId, MappingSource.AcceptedSuggestion);
        await QuestionRollup.SyncAsync(db, assessmentId, questions.Select(q => (q, q == question ? topicId : q.Mapping?.TopicId)).ToList(), tenant.UserId, clock.GetUtcNow(), ct);
    }

    private void Map(AssessmentQuestion question, Guid? topicId, MappingSource source)
    {
        if (question.Mapping?.TopicId == topicId) return; // unchanged: keep how it was chosen
        if (topicId is null)
        {
            db.QuestionTopicMappings.Remove(question.Mapping!);
        }
        else if (question.Mapping is { } mapping)
        {
            mapping.TopicId = topicId.Value;
            mapping.Source = source;
        }
        else
        {
            db.QuestionTopicMappings.Add(new QuestionTopicMapping { QuestionId = question.Id, TopicId = topicId.Value, Source = source });
        }
    }

    private async Task<Assessment> LoadAsync(Guid id, CancellationToken ct)
    {
        var assessment = await db.Assessments.AsNoTracking().Include(a => a.Term).FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException(nameof(Assessment), id);
        await db.EnsureAssignedAsync(tenant, Permissions.ScoresEnter, assessment.SchoolClassId, assessment.SubjectId, assessment.Term!.AcademicSessionId, ct);
        return assessment;
    }

    private Task<bool> HasMarksAsync(Guid assessmentId, CancellationToken ct) => db.StudentAnswers.AnyAsync(a => a.Question!.AssessmentId == assessmentId, ct);

    private async Task<string?> WhyNotEditableAsync(Guid assessmentId, bool hasQuestions, CancellationToken ct)
    {
        var a = await db.Assessments.AsNoTracking().Where(x => x.Id == assessmentId).Select(x => new { x.Status, x.Kind, x.TermId, x.SchoolClassId }).SingleAsync(ct);
        if (a.Status == AssessmentStatus.Locked) return "This assessment is locked. An admin must unlock it first.";
        if (await db.IsPublishedAsync(a.TermId, a.SchoolClassId, a.Kind, ct)) return "Results for this class and term are published, so the questions cannot change.";
        if (!hasQuestions && await db.SectionScores.AnyAsync(s => s.Section!.AssessmentId == assessmentId, ct))
            return "Scores were already entered by topic section. To mark question by question, create a new assessment.";
        return null;
    }

    private async Task ValidateAsync(Assessment assessment, IReadOnlyList<QuestionInput> questions, CancellationToken ct)
    {
        if (questions.Count == 0) return;
        var errors = new List<string>();
        if (questions.Count > MaxQuestions) errors.Add($"An assessment can have at most {MaxQuestions} questions.");
        if (questions.Any(q => q.MaxMark <= 0 || decimal.Round(q.MaxMark, 2) != q.MaxMark)) errors.Add("Every question needs marks above 0, with at most 2 decimal places.");
        if (questions.Sum(q => q.MaxMark) != assessment.MaxScore)
            errors.Add($"The question marks must add up to {assessment.MaxScore:0.##} (now {questions.Sum(q => q.MaxMark):0.##}).");
        if (questions.Any(q => q.Text is { Length: > 500 })) errors.Add("A question's text can be at most 500 characters.");
        var topicIds = questions.Select(q => q.TopicId).OfType<Guid>().Distinct().ToList();
        if (await db.Topics.CountAsync(t => topicIds.Contains(t.Id) && t.SubjectId == assessment.SubjectId, ct) != topicIds.Count)
            errors.Add("Every topic must belong to this subject.");
        if (errors.Count > 0) throw GradingService.Invalid("questions", errors);
    }
}
