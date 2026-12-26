using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

public sealed record DraftLearningPathRequest(Guid TermId, Guid StudentId, Guid SubjectId);

public sealed record LearningPathSummaryDto(
    Guid Id, RecommendationStatus Status, Guid TermId, string TermLabel, Guid StudentId, string StudentName, string ClassName,
    Guid SubjectId, string SubjectName, IReadOnlyList<string> Topics, int Weeks, DateOnly StartDate, DateOnly ReassessmentDate,
    DateTimeOffset CreatedAt, int ItemsDone, int ItemsTotal);

public sealed record LearningPathDto(
    LearningPathSummaryDto Info, LearningPathContent Content, LearningPathInput Evidence, string PromptVersion, string Model,
    string? FallbackFromModel, string? ReviewedBy, DateTimeOffset? ReviewedAt, string? ReviewNote, bool CanReview);

public sealed record EditLearningPathRequest(LearningPathContent Content, DateOnly? ReassessmentDate, string? Note);

/// <summary>What a parent sees: the approved path of their own child. No marks and no model details.</summary>
public sealed record LearningPathViewDto(
    Guid Id, string ChildFirstName, string SubjectName, string TermLabel, DateOnly StartDate, DateOnly ReassessmentDate, LearningPathContent Content);

/// <summary>The Learning Path agent, the review of its drafts, and the parent's read-only view.</summary>
public sealed class LearningPathService(
    IResultGenDbContext db, ITenantContext tenant, InsightsService insights, AgentCaller agents, NotificationWriter notifications, TimeProvider clock)
{
    public const string Agent = "learning-path";

    /// <summary>Every check for one chosen student. Throws what the page should show; returns the student's class.</summary>
    internal async Task<Guid> CheckAsync(DraftLearningPathRequest request, CancellationToken ct)
    {
        var term = await insights.TermAsync(request.TermId, ct);
        var classId = await ClassOfAsync(term, request.StudentId, ct);
        if (!await db.Subjects.AnyAsync(s => s.Id == request.SubjectId, ct)) throw new NotFoundException(nameof(Subject), request.SubjectId);
        await insights.EnsureAssignedAsync(StaffScope(Permissions.AiGenerate), term.AcademicSessionId, classId, request.SubjectId, ct);
        if (await HasOpenPathAsync(request.TermId, request.SubjectId, request.StudentId, ct))
            throw new ConflictException("This student already has a learning path for this subject and term. Review or reject it first.");
        var data = await insights.LoadAsync(term, classId, request.SubjectId, ct, onlyStudent: request.StudentId);
        var mastery = MasteryCalculator.Calculate(data.Input);
        if (!mastery.EnoughData) throw new ConflictException(mastery.NotEnoughDataReason!);
        if (!mastery.Students.Single().Topics.Any(t => t.Level == MasteryLevel.Gap))
            throw new ConflictException($"This student is not below the {data.Input.Threshold:0.#}% threshold in any topic, so there is no gap to plan for.");
        return classId;
    }

    /// <summary>In a class review: the first student in the gap agent's priority order who has no pending or approved
    /// path yet, so running the review again moves on to the next student.</summary>
    internal async Task<Guid> NextStudentAsync(Guid termId, Guid subjectId, GapDetection gaps, CancellationToken ct)
    {
        var codes = gaps.PriorityStudents.ToList();
        var students = await db.Students.AsNoTracking().Where(s => codes.Contains(s.PseudonymCode)).ToDictionaryAsync(s => s.PseudonymCode, s => s.Id, ct);
        foreach (var code in codes.Where(students.ContainsKey))
        {
            if (!await HasOpenPathAsync(termId, subjectId, students[code], ct)) return students[code];
        }

        throw new ConflictException("Every student with a gap already has a learning path for this subject and term.");
    }

    /// <summary>Checks again, calls the agent and saves the path as Pending. Returns its id.</summary>
    internal async Task<Guid> DraftAsync(DraftLearningPathRequest request, CancellationToken ct)
    {
        var classId = await CheckAsync(request, ct);
        var term = await insights.TermAsync(request.TermId, ct);
        var data = await insights.LoadAsync(term, classId, request.SubjectId, ct, onlyStudent: request.StudentId);
        var student = MasteryCalculator.Calculate(data.Input).Students.Single();
        var level = await db.SchoolClasses.Where(c => c.Id == classId).Select(c => c.Level).FirstAsync(ct);
        var subject = await db.Subjects.Where(s => s.Id == request.SubjectId).Select(s => s.Name).FirstAsync(ct);
        var topicNames = data.Input.Topics.ToDictionary(t => t.Id, t => t.Name);
        var (gaps, weeks) = LearningPathPlanner.Plan(student, data.Input.Topics);
        var input = new LearningPathInput(level, subject, TermLabels.Full(term.SessionName, term.Name), data.Input.Threshold, gaps,
            student.Topics.Where(t => t.Level == MasteryLevel.Strength).Select(t => topicNames[t.TopicId]).ToList(), weeks);

        var call = await agents.CallAsync(Agent, PromptLibrary.LearningPathV1,
            "Write the learning path for this student (JSON):\n" + JsonSerializer.Serialize(input, InterventionEvidence.Json),
            raw => LearningPathValidator.Validate(raw, input), ct);
        if (call.Value is null) throw new UpstreamFailedException(AgentCaller.Problem(call.Status) + " Please try again.");

        var start = LearningPathPlanner.StartDate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        var path = Create(request, classId, input, call.Value, data.Input.Topics.ToDictionary(t => t.Name, t => t.Id), start);
        path.Model = call.Model;
        path.FallbackFromModel = call.FallbackFromModel;
        path.RequestedByUserId = tenant.UserId;
        path.CreatedAt = clock.GetUtcNow();
        db.LearningPaths.Add(path);
        db.AuditLogs.Add(AuditLog.Create(tenant, "ai.learning-path.created", nameof(LearningPath), path.Id,
            new { Agent, studentId = request.StudentId, path.Model, path.FallbackFromModel }));
        await db.SaveChangesAsync(ct);
        return path.Id;
    }

    /// <summary>Builds a Pending path from validated content. Also used by the demo seed.</summary>
    public static LearningPath Create(DraftLearningPathRequest request, Guid classId, LearningPathInput input, LearningPathContent content,
        IReadOnlyDictionary<string, Guid> topicIds, DateOnly start)
    {
        var path = new LearningPath
        {
            TermId = request.TermId, SchoolClassId = classId, SubjectId = request.SubjectId, StudentId = request.StudentId,
            Status = RecommendationStatus.Pending, Summary = content.Summary.Trim(), Limitations = content.Limitations.Trim(),
            StartDate = start, ReassessmentDate = LearningPathPlanner.ReassessmentDate(start, input.Weeks.Count),
            PromptVersion = PromptLibrary.LearningPathV1, Model = "",
            OutputJson = JsonSerializer.Serialize(content, InterventionEvidence.Json),
            EvidenceJson = JsonSerializer.Serialize(input, InterventionEvidence.Json),
        };
        path.Activities.AddRange(Rows(path.Id, content, topicIds));
        return path;
    }

    // ---- staff ----

    public async Task<IReadOnlyList<LearningPathSummaryDto>> ListAsync(RecommendationStatus? status, CancellationToken ct) =>
        await SummariesAsync(await Visible().Include(p => p.Activities).AsNoTracking()
            .Where(p => status == null || p.Status == status).OrderByDescending(p => p.CreatedAt).Take(200).ToListAsync(ct), ct);

    public async Task<LearningPathDto> GetAsync(Guid id, CancellationToken ct)
    {
        var path = await Visible().Include(p => p.Activities).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException(nameof(LearningPath), id);
        var info = (await SummariesAsync([path], ct)).Single();
        var reviewer = path.ReviewedByUserId is { } r ? await db.Users.Where(u => u.Id == r).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        return new LearningPathDto(info, Content(path, await TopicNamesAsync([path], ct)),
            JsonSerializer.Deserialize<LearningPathInput>(path.EvidenceJson, InterventionEvidence.Json)!,
            path.PromptVersion, path.Model, path.FallbackFromModel, reviewer, path.ReviewedAt, path.ReviewNote, path.Status == RecommendationStatus.Pending);
    }

    public Task<LearningPathDto> ApproveAsync(Guid id, ReviewRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Approved, null, request.Note, ct);

    public Task<LearningPathDto> RejectAsync(Guid id, ReviewRequest request, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(request.Note)
            ? throw GradingService.Invalid("note", ["Please say briefly why the learning path is rejected."])
            : ReviewAsync(id, RecommendationStatus.Rejected, null, request.Note, ct);

    public Task<LearningPathDto> EditAndApproveAsync(Guid id, EditLearningPathRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Edited, request.Content is null ? throw GradingService.Invalid("content", ["The edited path is required."]) : request, request.Note, ct);

    private async Task<LearningPathDto> ReviewAsync(Guid id, RecommendationStatus decision, EditLearningPathRequest? edited, string? note, CancellationToken ct)
    {
        var path = await Visible().Include(p => p.Activities).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException(nameof(LearningPath), id);
        if (path.Status != RecommendationStatus.Pending) throw new ConflictException($"This learning path was already reviewed ({path.Status}).");
        if (note is { Length: > 500 }) throw GradingService.Invalid("note", ["The note must be at most 500 characters."]);

        if (edited is not null)
        {
            var input = JsonSerializer.Deserialize<LearningPathInput>(path.EvidenceJson, InterventionEvidence.Json)!;
            var errors = LearningPathValidator.Check(edited.Content, input);
            if (edited.ReassessmentDate is { } date && date <= path.StartDate) errors.Add("The reassessment date must be after the start date.");
            if (errors.Count > 0) throw GradingService.Invalid("content", errors);

            var topicIds = path.Activities.Select(a => a.TopicId).Distinct().ToList();
            var topics = await db.Topics.Where(t => topicIds.Contains(t.Id)).ToDictionaryAsync(t => t.Name, t => t.Id, ct);
            db.LearningPathActivities.RemoveRange(path.Activities);
            db.LearningPathActivities.AddRange(Rows(path.Id, edited.Content, topics));
            path.Summary = edited.Content.Summary.Trim();
            path.Limitations = edited.Content.Limitations.Trim();
            path.ReassessmentDate = edited.ReassessmentDate ?? path.ReassessmentDate;
        }

        path.Status = decision;
        path.ReviewedByUserId = tenant.RequireUserId();
        path.ReviewedAt = clock.GetUtcNow();
        path.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        db.AuditLogs.Add(AuditLog.Create(tenant, $"ai.learning-path.{decision.ToString().ToLowerInvariant()}", nameof(LearningPath), id, new { hasNote = path.ReviewNote is not null }));
        if (decision != RecommendationStatus.Rejected)
        {
            var subject = await db.Subjects.Where(x => x.Id == path.SubjectId).Select(x => x.Name).FirstAsync(ct);
            await notifications.AddForStudentsAsync(NotificationType.LearningPath, id, [path.StudentId], (child, _) =>
                ($"{(child is null ? "Your" : $"{child}'s")} {subject} learning path is ready", "A weekly practice plan, checked by the teacher.", child is null ? "/#learning-path" : "/my-learning-paths"), ct);
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---- parents ----

    /// <summary>Approved paths of the parent's own children. Pending and rejected ones are never listed.</summary>
    public async Task<IReadOnlyList<LearningPathViewDto>> ForMyChildrenAsync(CancellationToken ct)
    {
        if (tenant.RequireScope(Permissions.ResultsView) != PermissionScope.Linked) throw new ForbiddenException("This view is for parents.");
        var userId = tenant.RequireUserId();
        var paths = await db.LearningPaths.Include(p => p.Activities).AsNoTracking()
            .Where(p => p.Status == RecommendationStatus.Approved || p.Status == RecommendationStatus.Edited)
            .Where(p => db.ParentStudentLinks.Any(l => l.ParentUserId == userId && l.StudentId == p.StudentId))
            .OrderByDescending(p => p.StartDate).Take(50).ToListAsync(ct);
        var studentIds = paths.Select(p => p.StudentId).ToList();
        var firstNames = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.FirstName, ct);
        var topics = await TopicNamesAsync(paths, ct);
        return paths.Zip(await SummariesAsync(paths, ct), (p, info) => new LearningPathViewDto(
            p.Id, firstNames[p.StudentId], info.SubjectName, info.TermLabel, p.StartDate, p.ReassessmentDate, Content(p, topics))).ToList();
    }

    // ---- helpers ----

    private PermissionScope StaffScope(string permission)
    {
        var scope = tenant.RequireScope(permission);
        return scope == PermissionScope.Linked ? throw new ForbiddenException("Learning paths are prepared by school staff.") : scope;
    }

    private async Task<Guid> ClassOfAsync(InsightsService.TermInfo term, Guid studentId, CancellationToken ct) =>
        await db.Enrollments.AsNoTracking().Where(e => e.StudentId == studentId && e.AcademicSessionId == term.AcademicSessionId)
            .Select(e => (Guid?)e.SchoolClassId).FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Student), studentId);

    private Task<bool> HasOpenPathAsync(Guid termId, Guid subjectId, Guid studentId, CancellationToken ct) =>
        db.LearningPaths.AnyAsync(p => p.TermId == termId && p.SubjectId == subjectId && p.StudentId == studentId && p.Status != RecommendationStatus.Rejected, ct);

    /// <summary>Admins: the whole school. Teachers: the classes and subjects they teach.</summary>
    private IQueryable<LearningPath> Visible()
    {
        if (StaffScope(Permissions.AiReview) == PermissionScope.School) return db.LearningPaths;
        var userId = tenant.RequireUserId();
        return db.LearningPaths.Where(p => db.TeacherAssignments.Any(a =>
            a.TeacherUserId == userId && a.SchoolClassId == p.SchoolClassId && a.SubjectId == p.SubjectId &&
            db.Terms.Any(t => t.Id == p.TermId && t.AcademicSessionId == a.AcademicSessionId)));
    }

    private static IEnumerable<LearningPathActivity> Rows(Guid pathId, LearningPathContent content, IReadOnlyDictionary<string, Guid> topicIds) =>
        content.Weeks.SelectMany(week => new[] { (Kind: PathItemKind.Objective, Text: week.Objective) }
            .Concat(week.Activities.Select(a => (Kind: PathItemKind.Activity, Text: a)))
            .Concat(week.PracticeQuestions.Select(q => (Kind: PathItemKind.PracticeQuestion, Text: q)))
            .Concat(week.Resources.Select(r => (Kind: PathItemKind.Resource, Text: r)))
            .Append((Kind: PathItemKind.Target, Text: week.Target))
            .Select((item, order) => new LearningPathActivity
            {
                LearningPathId = pathId, TopicId = topicIds[week.Topic], Week = week.Week, Order = order,
                Kind = item.Kind, Difficulty = week.Difficulty, Text = item.Text.Trim(),
            }));

    private static LearningPathContent Content(LearningPath path, IReadOnlyDictionary<Guid, string> topics) => new(
        path.Summary,
        path.Activities.GroupBy(a => a.Week).OrderBy(g => g.Key).Select(g =>
        {
            List<string> Of(PathItemKind kind) => g.Where(a => a.Kind == kind).OrderBy(a => a.Order).Select(a => a.Text).ToList();
            var first = g.First();
            return new PathWeek(g.Key, topics.GetValueOrDefault(first.TopicId, ""), first.Difficulty, Of(PathItemKind.Objective).FirstOrDefault() ?? "",
                Of(PathItemKind.Activity), Of(PathItemKind.PracticeQuestion), Of(PathItemKind.Resource), Of(PathItemKind.Target).FirstOrDefault() ?? "");
        }).ToList(),
        path.Limitations);

    private async Task<Dictionary<Guid, string>> TopicNamesAsync(IReadOnlyList<LearningPath> paths, CancellationToken ct)
    {
        var ids = paths.SelectMany(p => p.Activities).Select(a => a.TopicId).Distinct().ToList();
        return await db.Topics.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
    }

    private async Task<List<LearningPathSummaryDto>> SummariesAsync(IReadOnlyList<LearningPath> paths, CancellationToken ct)
    {
        var studentIds = paths.Select(p => p.StudentId).Distinct().ToList();
        var classIds = paths.Select(p => p.SchoolClassId).Distinct().ToList();
        var subjectIds = paths.Select(p => p.SubjectId).Distinct().ToList();
        var termIds = paths.Select(p => p.TermId).Distinct().ToList();
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.LastName + " " + s.FirstName, ct);
        var classes = await db.SchoolClasses.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var subjects = await db.Subjects.AsNoTracking().Where(s => subjectIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id)).Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        var topics = await TopicNamesAsync(paths, ct);
        return paths.Select(p => new LearningPathSummaryDto(p.Id, p.Status, p.TermId, terms.GetValueOrDefault(p.TermId, ""), p.StudentId,
            students.GetValueOrDefault(p.StudentId, ""), classes.GetValueOrDefault(p.SchoolClassId, ""), p.SubjectId, subjects.GetValueOrDefault(p.SubjectId, ""),
            p.Activities.OrderBy(a => a.Week).Select(a => topics.GetValueOrDefault(a.TopicId, "")).Distinct().ToList(),
            p.Activities.Select(a => a.Week).Distinct().Count(), p.StartDate, p.ReassessmentDate, p.CreatedAt,
            p.Activities.Count(a => a.DoneAt != null), p.Activities.Count(a => a.Kind is PathItemKind.Activity or PathItemKind.PracticeQuestion))).ToList();
    }
}
