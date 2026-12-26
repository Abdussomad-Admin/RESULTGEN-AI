using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public sealed record MySubjectResultDto(string SubjectName, IReadOnlyList<decimal?> ComponentScores, decimal? Total, string? Grade, string? Remark, bool IsIncomplete);

/// <summary>One published term. Deliberately without position or class figures: a student never sees a rank here.</summary>
public sealed record MyTermResultDto(
    Guid TermId, string TermLabel, string ClassName, DateTimeOffset? PublishedAt, decimal? Average,
    IReadOnlyList<ComponentHeader> Components, IReadOnlyList<MySubjectResultDto> Subjects);

public sealed record MyTopicDto(string Topic, decimal Percent, MasteryLevel Level, bool LimitedEvidence);

public sealed record MySubjectTopicsDto(Guid SubjectId, string SubjectName, IReadOnlyList<MyTopicDto> Topics, IReadOnlyList<ProgressPoint> Progress);

public sealed record MyPathItemDto(Guid Id, PathItemKind Kind, string Text, bool Done);

public sealed record MyPathWeekDto(
    int Week, string Topic, string Difficulty, string Objective, string Target, IReadOnlyList<string> Resources, IReadOnlyList<MyPathItemDto> Items);

public sealed record MyPathDto(
    Guid Id, string SubjectName, string TermLabel, DateOnly StartDate, DateOnly ReassessmentDate, string Summary,
    IReadOnlyList<MyPathWeekDto> Weeks, int Done, int Total);

public sealed record MyLearningDto(
    string FirstName, string? ClassName, IReadOnlyList<MyTermResultDto> Results, string? TopicsTermLabel,
    IReadOnlyList<MySubjectTopicsDto> Subjects, IReadOnlyList<MyPathDto> Paths);

public sealed record MarkDoneRequest(bool Done);

/// <summary>
/// What a signed-in student sees: only their own record, found through Student.UserId, never through an id the browser
/// sends. Students have the single permission self.view, so every staff and parent endpoint refuses them. Marks and
/// topics appear only for terms whose results are published; learning paths only after a teacher approved them.
/// </summary>
public sealed class MyLearningService(IResultGenDbContext db, ITenantContext tenant, InsightsService insights, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<MyLearningDto> GetAsync(CancellationToken ct)
    {
        var me = await MeAsync(ct);
        var student = await db.Students.AsNoTracking().Where(s => s.Id == me)
            .Select(s => new
            {
                s.FirstName,
                ClassName = s.Enrollments.Where(e => e.AcademicSession!.IsCurrent).Select(e => e.SchoolClass!.Name).FirstOrDefault(),
            }).SingleAsync(ct);

        var sheets = await db.StudentTermSummaries.AsNoTracking().Where(r => r.StudentId == me)
            .Join(db.ResultSheets.Where(s => s.Status == ResultSheetStatus.Published), r => r.ResultSheetId, s => s.Id, (r, s) => new
            {
                s.Id, s.TermId, s.SchoolClassId, ClassName = s.SchoolClass!.Name, SessionName = s.Term!.AcademicSession!.Name, TermName = s.Term.Name,
                SessionStart = s.Term.AcademicSession.StartDate, s.PublishedAt, s.ComponentsJson, s.SubjectsJson, r.Average,
            }).ToListAsync(ct);
        sheets = sheets.OrderByDescending(s => s.SessionStart).ThenByDescending(s => s.TermName).ToList();
        var sheetIds = sheets.Select(s => s.Id).ToList();
        var rows = (await db.StudentSubjectResults.AsNoTracking().Where(r => r.StudentId == me && sheetIds.Contains(r.ResultSheetId)).ToListAsync(ct))
            .ToLookup(r => r.ResultSheetId);

        var results = sheets.Select(s =>
        {
            var bySubject = rows[s.Id].ToDictionary(r => r.SubjectId);
            return new MyTermResultDto(s.TermId, TermLabels.Full(s.SessionName, s.TermName), s.ClassName, s.PublishedAt, s.Average,
                JsonSerializer.Deserialize<List<ComponentHeader>>(s.ComponentsJson!, Json)!,
                JsonSerializer.Deserialize<List<SubjectHeader>>(s.SubjectsJson!, Json)!.Where(x => bySubject.ContainsKey(x.Id)).Select(x =>
                {
                    var r = bySubject[x.Id];
                    return new MySubjectResultDto(x.Name, JsonSerializer.Deserialize<List<decimal?>>(r.ComponentScoresJson, Json)!, r.Total, r.Grade, r.Remark, r.IsIncomplete);
                }).ToList());
        }).ToList();

        var subjects = new List<MySubjectTopicsDto>();
        if (sheets.Count > 0)
        {
            // Topics come from the latest published term; the progress line runs over every published term.
            var headers = JsonSerializer.Deserialize<List<SubjectHeader>>(sheets[0].SubjectsJson!, Json)!;
            foreach (var subject in headers)
            {
                var progress = new List<ProgressPoint>();
                IReadOnlyList<MyTopicDto> topics = [];
                foreach (var sheet in sheets)
                {
                    var data = await insights.LoadAsync(await insights.TermAsync(sheet.TermId, ct), sheet.SchoolClassId, subject.Id, ct, onlyStudent: me);
                    progress.AddRange(ProgressLine.For(data.Input, me));
                    if (sheet != sheets[0]) continue;
                    var names = data.Input.Topics.ToDictionary(t => t.Id, t => t.Name);
                    topics = MasteryCalculator.Calculate(data.Input).Students.SingleOrDefault()?.Topics.Where(t => t.Percent is not null)
                        .OrderByDescending(t => t.Percent).Select(t => new MyTopicDto(names[t.TopicId], t.Percent!.Value, t.Level, t.LimitedEvidence)).ToList() ?? [];
                }

                subjects.Add(new MySubjectTopicsDto(subject.Id, subject.Name, topics, progress.OrderBy(p => p.Date ?? DateOnly.MaxValue).ToList()));
            }
        }

        return new MyLearningDto(student.FirstName, student.ClassName, results, results.FirstOrDefault()?.TermLabel, subjects, await PathsAsync(me, ct));
    }

    /// <summary>Ticks or unticks an activity or practice question of the student's own approved path.</summary>
    public async Task MarkAsync(Guid activityId, MarkDoneRequest request, CancellationToken ct)
    {
        var me = await MeAsync(ct);
        var item = await db.LearningPathActivities.FirstOrDefaultAsync(a => a.Id == activityId
                && (a.Kind == PathItemKind.Activity || a.Kind == PathItemKind.PracticeQuestion)
                && db.LearningPaths.Any(p => p.Id == a.LearningPathId && p.StudentId == me
                    && (p.Status == RecommendationStatus.Approved || p.Status == RecommendationStatus.Edited)), ct)
            ?? throw new NotFoundException(nameof(LearningPathActivity), activityId);
        if (item.DoneAt is null == !request.Done) return;
        item.DoneAt = request.Done ? clock.GetUtcNow() : null;
        await db.SaveChangesAsync(ct);
    }

    private async Task<Guid> MeAsync(CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SelfView);
        var userId = tenant.RequireUserId();
        return await db.Students.Where(s => s.UserId == userId).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct)
            ?? throw new ForbiddenException("This account is not linked to a student record. Ask the school office.");
    }

    private async Task<IReadOnlyList<MyPathDto>> PathsAsync(Guid me, CancellationToken ct)
    {
        var paths = await db.LearningPaths.Include(p => p.Activities).AsNoTracking()
            .Where(p => p.StudentId == me && (p.Status == RecommendationStatus.Approved || p.Status == RecommendationStatus.Edited))
            .OrderByDescending(p => p.StartDate).Take(20).ToListAsync(ct);
        var subjectNames = await db.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var termIds = paths.Select(p => p.TermId).Distinct().ToList();
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id)).Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        var topicIds = paths.SelectMany(p => p.Activities).Select(a => a.TopicId).Distinct().ToList();
        var topics = await db.Topics.AsNoTracking().Where(t => topicIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        return paths.Select(p =>
        {
            var weeks = p.Activities.GroupBy(a => a.Week).OrderBy(g => g.Key).Select(g =>
            {
                var lines = g.OrderBy(a => a.Order).ToList();
                string One(PathItemKind kind) => lines.FirstOrDefault(a => a.Kind == kind)?.Text ?? "";
                return new MyPathWeekDto(g.Key, topics.GetValueOrDefault(lines[0].TopicId, ""), lines[0].Difficulty, One(PathItemKind.Objective), One(PathItemKind.Target),
                    lines.Where(a => a.Kind == PathItemKind.Resource).Select(a => a.Text).ToList(),
                    lines.Where(a => a.Kind is PathItemKind.Activity or PathItemKind.PracticeQuestion)
                        .Select(a => new MyPathItemDto(a.Id, a.Kind, a.Text, a.DoneAt is not null)).ToList());
            }).ToList();
            var items = weeks.SelectMany(w => w.Items).ToList();
            return new MyPathDto(p.Id, subjectNames.GetValueOrDefault(p.SubjectId, ""), terms.GetValueOrDefault(p.TermId, ""), p.StartDate, p.ReassessmentDate,
                p.Summary, weeks, items.Count(i => i.Done), items.Count);
        }).ToList();
    }
}
