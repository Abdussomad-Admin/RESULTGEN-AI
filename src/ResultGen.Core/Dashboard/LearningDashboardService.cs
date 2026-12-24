using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Ai;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Interventions;

namespace ResultGen.Core.Dashboard;

public sealed record WeakTopicDto(
    Guid TermId, Guid SchoolClassId, string ClassName, Guid SubjectId, string SubjectName, Guid TopicId, string TopicName,
    decimal AverageMastery, int StudentsBelowThreshold, int StudentsWithData);

public sealed record LearningDashboardDto(
    bool SchoolWide,
    decimal Threshold,
    IReadOnlyList<WeakTopicDto> WeakestTopics,
    IReadOnlyList<InterventionSummaryDto> ActiveInterventions,
    int PendingInterventionPlans,
    int PendingParentReports);

/// <summary>Learning cards for the staff dashboard (FR-8.1, FR-8.3): the weakest topic of each class and subject
/// the user can see this term, active interventions with their latest measured change, and pending AI reviews.
/// Teachers see their assignments; admins see the whole school. Parents use ParentReportService.MyChildrenAsync.</summary>
public sealed class LearningDashboardService(
    IResultGenDbContext db,
    InsightsService insights,
    InterventionTrackingService interventions,
    InterventionService plans,
    ParentReportService parentReports)
{
    public const int MaxWeakTopics = 6;

    public async Task<LearningDashboardDto> GetAsync(CancellationToken ct)
    {
        var scope = insights.RequireStaffScope();
        var termId = await db.Terms.AsNoTracking().Where(t => t.IsCurrent).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        var threshold = await insights.ThresholdAsync(ct);
        var weakest = new List<WeakTopicDto>();

        if (termId is { } id)
        {
            var term = await insights.TermAsync(id, ct);
            var options = await insights.OptionsAsync(id, ct);
            var inputs = await insights.LoadManyAsync(term, options.Select(o => (o.SchoolClassId, o.SubjectId)).ToList(), ct);
            foreach (var option in options)
            {
                var result = MasteryCalculator.Calculate(inputs[(option.SchoolClassId, option.SubjectId)]);
                var top = result.TopicsWeakestFirst.FirstOrDefault();
                if (!result.EnoughData || top?.AverageMastery is null) continue;
                weakest.Add(new WeakTopicDto(id, option.SchoolClassId, option.ClassName, option.SubjectId, option.SubjectName,
                    top.TopicId, top.Name, top.AverageMastery.Value, top.StudentsBelowThreshold, top.StudentsWithData));
            }
        }

        var active = await interventions.ListAsync(InterventionStatus.Active, ct);
        return new LearningDashboardDto(
            scope == PermissionScope.School,
            threshold,
            weakest.OrderBy(w => w.AverageMastery).ThenBy(w => w.ClassName, StringComparer.Ordinal).Take(MaxWeakTopics).ToList(),
            active.Take(5).ToList(),
            await plans.PendingCountAsync(ct),
            await parentReports.PendingCountAsync(ct));
    }
}
