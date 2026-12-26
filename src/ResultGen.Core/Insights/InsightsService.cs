using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Insights;

public sealed record InsightOptionDto(Guid SchoolClassId, string ClassName, Guid SubjectId, string SubjectName, string SubjectCode);

public sealed record StudentRefDto(Guid StudentId, string Name, string AdmissionNumber, decimal? Percent, bool LimitedEvidence);

public sealed record TopicInsightDto(
    Guid TopicId, string Name, decimal? AverageMastery, int StudentsWithData, int StudentsBelowThreshold,
    IReadOnlyList<StudentRefDto> NeedingSupport);

public sealed record TopicCellDto(Guid TopicId, decimal? Percent, MasteryLevel Level, bool LimitedEvidence, int AssessmentCount, int QuestionCount, EvidenceConfidence Confidence);

public sealed record StudentTopicsRowDto(Guid StudentId, string Name, string AdmissionNumber, IReadOnlyList<TopicCellDto> Topics);

public sealed record ClassInsightsDto(
    Guid TermId, string TermLabel, Guid SchoolClassId, string ClassName, Guid SubjectId, string SubjectName,
    decimal Threshold, bool EnoughData, string? Message, int AssessmentCount,
    IReadOnlyList<TopicInsightDto> TopicsWeakestFirst,
    IReadOnlyList<TopicInsightDto> TopicsInOrder,
    IReadOnlyList<StudentTopicsRowDto> Students);

public sealed record TopicMasteryDto(
    Guid TopicId, string Name, decimal Earned, decimal Available, decimal? Percent, int AssessmentCount,
    MasteryLevel Level, bool LimitedEvidence, IReadOnlyList<EvidenceItem> Evidence, int QuestionCount, EvidenceConfidence Confidence);

public sealed record SubjectInsightDto(Guid SubjectId, string SubjectName, bool EnoughData, string? Message, IReadOnlyList<TopicMasteryDto> Topics);

public sealed record StudentInsightsDto(
    Guid StudentId, string Name, string AdmissionNumber, Guid SchoolClassId, string ClassName, Guid TermId, string TermLabel,
    decimal Threshold, IReadOnlyList<SubjectInsightDto> Subjects);

public sealed record InsightSettingsDto(decimal GapThreshold, decimal StrengthFrom);

/// <summary>Topic mastery and learning gaps for staff (FR-5.1 to FR-5.4). Teachers see only the classes and
/// subjects they are assigned to; admins see the whole school. Parents are not given insights in the MVP.</summary>
public sealed class InsightsService(IResultGenDbContext db, ITenantContext tenant)
{
    public const decimal MinThreshold = 10m;
    public const decimal MaxThreshold = 69m;

    /// <summary>The class and subject pairs the user can open insights for in a term.</summary>
    public async Task<IReadOnlyList<InsightOptionDto>> OptionsAsync(Guid termId, CancellationToken ct)
    {
        var scope = RequireStaffScope();
        var term = await TermAsync(termId, ct);
        var withAssessments = db.Assessments.Where(a => a.TermId == termId);

        IQueryable<InsightOptionDto> query;
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            query = db.TeacherAssignments
                .Where(a => a.TeacherUserId == userId && a.AcademicSessionId == term.AcademicSessionId)
                .Select(a => new InsightOptionDto(a.SchoolClassId, a.SchoolClass!.Name, a.SubjectId, a.Subject!.Name, a.Subject.Code));
        }
        else
        {
            query = withAssessments
                .Select(a => new InsightOptionDto(a.SchoolClassId, a.SchoolClass!.Name, a.SubjectId, a.Subject!.Name, a.Subject.Code))
                .Distinct();
        }

        var options = await query.AsNoTracking().ToListAsync(ct);
        return options.DistinctBy(o => (o.SchoolClassId, o.SubjectId))
            .OrderBy(o => o.ClassName, StringComparer.Ordinal).ThenBy(o => o.SubjectName, StringComparer.Ordinal).ToList();
    }

    public async Task<ClassInsightsDto> ClassAsync(Guid termId, Guid schoolClassId, Guid subjectId, CancellationToken ct)
    {
        var scope = RequireStaffScope();
        var term = await TermAsync(termId, ct);
        var className = await db.SchoolClasses.AsNoTracking().Where(c => c.Id == schoolClassId).Select(c => c.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(SchoolClass), schoolClassId);
        var subjectName = await db.Subjects.AsNoTracking().Where(s => s.Id == subjectId).Select(s => s.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Subject), subjectId);
        await EnsureAssignedAsync(scope, term.AcademicSessionId, schoolClassId, subjectId, ct);

        var data = await LoadAsync(term, schoolClassId, subjectId, ct);
        var result = MasteryCalculator.Calculate(data.Input);
        var names = data.Roster.ToDictionary(r => r.Id);

        IReadOnlyList<TopicInsightDto> topicDtos = result.TopicsWeakestFirst.Select(t => new TopicInsightDto(
            t.TopicId, t.Name, t.AverageMastery, t.StudentsWithData, t.StudentsBelowThreshold,
            result.Students
                .Select(s => (Student: names[s.StudentId], Mastery: s.Topics.Single(m => m.TopicId == t.TopicId)))
                .Where(x => x.Mastery.Level == MasteryLevel.Gap)
                .OrderBy(x => x.Mastery.Percent).ThenBy(x => x.Student.Name, StringComparer.Ordinal)
                .Select(x => new StudentRefDto(x.Student.Id, x.Student.Name, x.Student.AdmissionNumber, x.Mastery.Percent, x.Mastery.LimitedEvidence))
                .ToList())).ToList();

        var rows = result.Students.Select(s =>
        {
            var student = names[s.StudentId];
            return new StudentTopicsRowDto(student.Id, student.Name, student.AdmissionNumber,
                s.Topics.Select(t => new TopicCellDto(t.TopicId, t.Percent, t.Level, t.LimitedEvidence, t.AssessmentCount, t.QuestionCount, t.Confidence)).ToList());
        }).ToList();

        var inOrder = data.Input.Topics.Select(t => topicDtos.FirstOrDefault(d => d.TopicId == t.Id))
            .OfType<TopicInsightDto>().ToList();

        return new ClassInsightsDto(termId, TermLabels.Full(term.SessionName, term.Name), schoolClassId, className, subjectId, subjectName,
            data.Input.Threshold, result.EnoughData, result.NotEnoughDataReason, data.Input.Assessments.Count,
            topicDtos, inOrder, rows);
    }

    public async Task<StudentInsightsDto> StudentAsync(Guid termId, Guid studentId, CancellationToken ct)
    {
        var scope = RequireStaffScope();
        var term = await TermAsync(termId, ct);
        var student = await db.Students.AsNoTracking().Where(s => s.Id == studentId)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.AdmissionNumber }).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Student), studentId);
        var enrollment = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.AcademicSessionId == term.AcademicSessionId)
            .Select(e => new { e.SchoolClassId, ClassName = e.SchoolClass!.Name }).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Student), studentId);

        var subjectIds = await db.Assessments.AsNoTracking()
            .Where(a => a.TermId == termId && a.SchoolClassId == enrollment.SchoolClassId)
            .Select(a => a.SubjectId).Distinct().ToListAsync(ct);
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            var taught = await db.TeacherAssignments.AsNoTracking()
                .Where(a => a.TeacherUserId == userId && a.SchoolClassId == enrollment.SchoolClassId && a.AcademicSessionId == term.AcademicSessionId)
                .Select(a => a.SubjectId).ToListAsync(ct);
            if (taught.Count == 0) throw new ForbiddenException("You do not teach this student's class.");
            subjectIds = subjectIds.Intersect(taught).ToList();
        }

        var subjects = await db.Subjects.AsNoTracking().Where(s => subjectIds.Contains(s.Id))
            .OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToListAsync(ct);

        var subjectDtos = new List<SubjectInsightDto>();
        foreach (var subject in subjects)
        {
            var data = await LoadAsync(term, enrollment.SchoolClassId, subject.Id, ct, onlyStudent: studentId);
            var result = MasteryCalculator.Calculate(data.Input);
            var topicNames = data.Input.Topics.ToDictionary(t => t.Id, t => t.Name);
            var mine = result.Students.SingleOrDefault(s => s.StudentId == studentId);
            subjectDtos.Add(new SubjectInsightDto(subject.Id, subject.Name, result.EnoughData, result.NotEnoughDataReason,
                mine is null ? [] : mine.Topics.Select(t => new TopicMasteryDto(t.TopicId, topicNames[t.TopicId], t.Earned, t.Available,
                    t.Percent, t.AssessmentCount, t.Level, t.LimitedEvidence, t.Evidence, t.QuestionCount, t.Confidence)).ToList()));
        }

        return new StudentInsightsDto(student.Id, $"{student.LastName} {student.FirstName}", student.AdmissionNumber,
            enrollment.SchoolClassId, enrollment.ClassName, termId, TermLabels.Full(term.SessionName, term.Name),
            await ThresholdAsync(ct), subjectDtos);
    }

    public async Task<InsightSettingsDto> SettingsAsync(CancellationToken ct)
    {
        RequireStaffScope();
        return new InsightSettingsDto(await ThresholdAsync(ct), MasteryCalculator.StrengthFrom);
    }

    public async Task<InsightSettingsDto> SaveSettingsAsync(decimal gapThreshold, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        if (gapThreshold < MinThreshold || gapThreshold > MaxThreshold || decimal.Round(gapThreshold, 0) != gapThreshold)
        {
            throw ResultGen.Core.Results.GradingService.Invalid(nameof(gapThreshold),
                [$"The gap threshold must be a whole number from {MinThreshold:0} to {MaxThreshold:0}."]);
        }

        var school = await db.Schools.FirstAsync(s => s.Id == tenant.SchoolId, ct);
        var before = school.GapThreshold;
        school.GapThreshold = gapThreshold;
        db.AuditLogs.Add(AuditLog.Create(tenant, "insights.threshold-changed", nameof(School), school.Id, new { before, after = gapThreshold }));
        await db.SaveChangesAsync(ct);
        return new InsightSettingsDto(gapThreshold, MasteryCalculator.StrengthFrom);
    }

    // ---- shared with the AI orchestrator ----

    internal sealed record TermInfo(Guid Id, Guid AcademicSessionId, string SessionName, TermName Name);

    internal sealed record RosterStudent(Guid Id, string Name, string AdmissionNumber, string PseudonymCode);

    internal sealed record LoadedData(MasteryInput Input, IReadOnlyList<RosterStudent> Roster);

    internal PermissionScope RequireStaffScope()
    {
        var scope = tenant.RequireScope(Permissions.InsightsView);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Learning insights are for school staff.");
        return scope;
    }

    internal async Task<TermInfo> TermAsync(Guid termId, CancellationToken ct) =>
        await db.Terms.AsNoTracking().Where(t => t.Id == termId)
            .Select(t => new TermInfo(t.Id, t.AcademicSessionId, t.AcademicSession!.Name, t.Name))
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Term), termId);

    internal async Task EnsureAssignedAsync(PermissionScope scope, Guid sessionId, Guid schoolClassId, Guid subjectId, CancellationToken ct)
    {
        if (scope != PermissionScope.Assigned) return;
        var userId = tenant.RequireUserId();
        var assigned = await db.TeacherAssignments.AnyAsync(a => a.TeacherUserId == userId && a.SchoolClassId == schoolClassId &&
                                                                 a.SubjectId == subjectId && a.AcademicSessionId == sessionId, ct);
        if (!assigned) throw new ForbiddenException("You do not teach this subject in this class.");
    }

    internal async Task<decimal> ThresholdAsync(CancellationToken ct) =>
        await db.Schools.AsNoTracking().Where(s => s.Id == tenant.SchoolId).Select(s => s.GapThreshold).FirstOrDefaultAsync(ct) is var t and > 0
            ? decimal.Round(t, 0) // always a whole number: shown as 50, not 50.00
            : MasteryCalculator.DefaultThreshold;

    /// <summary>Everything the calculator needs for one class, subject and term.</summary>
    internal async Task<LoadedData> LoadAsync(TermInfo term, Guid schoolClassId, Guid subjectId, CancellationToken ct, Guid? onlyStudent = null)
    {
        var roster = await db.Enrollments.AsNoTracking()
            .Where(e => e.SchoolClassId == schoolClassId && e.AcademicSessionId == term.AcademicSessionId)
            .Where(e => onlyStudent == null || e.StudentId == onlyStudent)
            .OrderBy(e => e.Student!.LastName).ThenBy(e => e.Student!.FirstName)
            .Select(e => new RosterStudent(e.StudentId, e.Student!.LastName + " " + e.Student.FirstName, e.Student.AdmissionNumber, e.Student.PseudonymCode))
            .ToListAsync(ct);

        var topics = await db.Topics.AsNoTracking().Where(t => t.SubjectId == subjectId)
            .OrderBy(t => t.Order).ThenBy(t => t.Name)
            .Select(t => new MasteryTopic(t.Id, t.Name, t.Order)).ToListAsync(ct);

        var assessments = await db.Assessments.AsNoTracking()
            .Where(a => a.TermId == term.Id && a.SchoolClassId == schoolClassId && a.SubjectId == subjectId)
            .Select(a => new MasteryAssessment(a.Id, a.Title, a.Kind, a.Date)).ToListAsync(ct);
        var assessmentIds = assessments.Select(a => a.Id).ToList();

        var studentIds = roster.Select(r => r.Id).ToList();
        var (sections, scores) = await MarkedPartsAsync(db.Assessments.Where(a => assessmentIds.Contains(a.Id)), ct, studentIds);

        return new LoadedData(new MasteryInput(topics, studentIds, assessments, sections, scores, await ThresholdAsync(ct)), roster);
    }

    /// <summary>The marked parts of the assessments: their questions where they are marked by question, else their topic sections.</summary>
    private async Task<(List<MasterySection> Sections, List<MasteryScore> Scores)> MarkedPartsAsync(
        IQueryable<Assessment> assessments, CancellationToken ct, IReadOnlyList<Guid>? students = null)
    {
        var byQuestion = assessments.Where(a => db.AssessmentQuestions.Any(q => q.AssessmentId == a.Id));
        var sections = await db.AssessmentSections.AsNoTracking()
            .Where(s => assessments.Any(a => a.Id == s.AssessmentId) && !byQuestion.Any(a => a.Id == s.AssessmentId))
            .OrderBy(s => s.AssessmentId).ThenBy(s => s.Order).Select(s => new MasterySection(s.Id, s.AssessmentId, s.TopicId, s.MaxScore, false, null)).ToListAsync(ct);
        var scores = await db.SectionScores.AsNoTracking()
            .Where(s => assessments.Any(a => a.Id == s.Section!.AssessmentId) && !byQuestion.Any(a => a.Id == s.Section!.AssessmentId))
            .Where(s => students == null || students.Contains(s.StudentId))
            .Select(s => new MasteryScore(s.SectionId, s.StudentId, s.Score)).ToListAsync(ct);
        sections.AddRange(await db.AssessmentQuestions.AsNoTracking().Where(q => assessments.Any(a => a.Id == q.AssessmentId))
            .OrderBy(q => q.AssessmentId).ThenBy(q => q.Number)
            .Select(q => new MasterySection(q.Id, q.AssessmentId, q.Mapping == null ? null : q.Mapping.TopicId, q.MaxMark, true, q.Text)).ToListAsync(ct));
        scores.AddRange(await db.StudentAnswers.AsNoTracking().Where(x => assessments.Any(a => a.Id == x.Question!.AssessmentId))
            .Where(x => students == null || students.Contains(x.StudentId))
            .Select(x => new MasteryScore(x.QuestionId, x.StudentId, x.Mark)).ToListAsync(ct));
        return (sections, scores);
    }

    /// <summary>Calculator inputs for many class and subject pairs in a fixed number of queries, for the dashboard.
    /// Must give the same input as LoadAsync for each pair (checked by an integration test).</summary>
    internal async Task<IReadOnlyDictionary<(Guid SchoolClassId, Guid SubjectId), MasteryInput>> LoadManyAsync(
        TermInfo term, IReadOnlyCollection<(Guid SchoolClassId, Guid SubjectId)> pairs, CancellationToken ct)
    {
        var classIds = pairs.Select(p => p.SchoolClassId).Distinct().ToList();
        var subjectIds = pairs.Select(p => p.SubjectId).Distinct().ToList();
        var threshold = await ThresholdAsync(ct);

        var rosters = (await db.Enrollments.AsNoTracking()
            .Where(e => classIds.Contains(e.SchoolClassId) && e.AcademicSessionId == term.AcademicSessionId)
            .OrderBy(e => e.Student!.LastName).ThenBy(e => e.Student!.FirstName)
            .Select(e => new { e.SchoolClassId, e.StudentId }).ToListAsync(ct)).ToLookup(e => e.SchoolClassId, e => e.StudentId);

        var topics = (await db.Topics.AsNoTracking().Where(t => subjectIds.Contains(t.SubjectId))
            .OrderBy(t => t.Order).ThenBy(t => t.Name)
            .Select(t => new { t.SubjectId, Topic = new MasteryTopic(t.Id, t.Name, t.Order) }).ToListAsync(ct))
            .ToLookup(t => t.SubjectId, t => t.Topic);

        var assessmentQuery = db.Assessments.AsNoTracking()
            .Where(a => a.TermId == term.Id && classIds.Contains(a.SchoolClassId) && subjectIds.Contains(a.SubjectId));
        var assessments = (await assessmentQuery
            .Select(a => new { a.SchoolClassId, a.SubjectId, Assessment = new MasteryAssessment(a.Id, a.Title, a.Kind, a.Date) }).ToListAsync(ct))
            .ToLookup(a => (a.SchoolClassId, a.SubjectId), a => a.Assessment);
        var (sectionRows, scoreRows) = await MarkedPartsAsync(assessmentQuery, ct);
        var sections = sectionRows.ToLookup(s => s.AssessmentId);
        var scores = scoreRows.ToLookup(s => s.SectionId);

        return pairs.Distinct().ToDictionary(pair => pair, pair =>
        {
            var students = rosters[pair.SchoolClassId].ToList();
            var onRoster = students.ToHashSet();
            var pairAssessments = assessments[pair].ToList();
            var pairSections = pairAssessments.SelectMany(a => sections[a.Id]).ToList();
            var pairScores = pairSections.SelectMany(s => scores[s.Id]).Where(s => onRoster.Contains(s.StudentId)).ToList();
            return new MasteryInput(topics[pair.SubjectId].ToList(), students, pairAssessments, pairSections, pairScores, threshold);
        });
    }
}
