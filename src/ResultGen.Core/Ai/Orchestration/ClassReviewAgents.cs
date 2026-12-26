using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Insights;
using ResultGen.Core.Interventions;

namespace ResultGen.Core.Ai.Orchestration;

/// <summary>The four class analysis agents. Each one computes its typed evidence first, then asks the model for the
/// wording. If the model fails, the step is Partial: the evidence is still there for people and for later steps.</summary>
public sealed class ClassReviewAgents(IResultGenDbContext db, InsightsService insights, InterventionTrackingService tracking, AgentCaller agents)
{
    public const string AssessmentIntelligence = "assessment-intelligence";
    public const string PerformanceAnalysis = "performance-analysis";
    public const string LearningGapDetection = "learning-gap-detection";
    public const string ProgressMonitoring = "progress-monitoring";

    /// <summary>Checks the assessments' structure in code. The model is asked only when sections have no topic.</summary>
    public async Task<StepOutcome> AssessAsync(Guid termId, Guid classId, Guid subjectId, CancellationToken ct)
    {
        var (_, subject, _, data) = await LoadAsync(termId, classId, subjectId, ct);
        if (data.Input.Assessments.Count == 0) throw new ConflictException("There are no assessments for this class, subject and term yet.");

        // Teachers write the titles and question texts, so a title or text containing a student's name is replaced before anything leaves the school.
        var nameParts = data.Roster.SelectMany(r => r.Name.Split(' ')).Where(n => n.Length > 2).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var safeInput = data.Input with
        {
            Assessments = data.Input.Assessments.Select(a => HasName(a.Title) ? a with { Title = "Assessment" } : a).ToList(),
            Sections = data.Input.Sections.Select(s => s.Text is { } text && HasName(text) ? s with { Text = null } : s).ToList(),
        };
        bool HasName(string text) => text.Split([.. text.Where(c => !char.IsLetter(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries).Any(nameParts.Contains);
        var check = AssessmentStructureChecker.Check(subject, safeInput);
        if (!check.Unmapped.Any())
        {
            return new StepOutcome(StepStatus.Succeeded, "Checked by code. Every section and question has a topic, so no AI was needed.", check);
        }

        var call = await agents.CallAsync(AssessmentIntelligence, PromptLibrary.AssessmentIntelligenceV2,
            Prompt("Assessment structure", check.ForModel()),
            raw => AgentText.Read<AssessmentAdvice>(raw, advice => AssessmentStructureChecker.CheckAdvice(advice, check)), ct);
        return Outcome(call, check);
    }

    public async Task<StepOutcome> AnalyseAsync(Guid termId, Guid classId, Guid subjectId, CancellationToken ct)
    {
        var (className, subject, term, data) = await LoadAsync(termId, classId, subjectId, ct);
        var mastery = Mastery(data.Input);
        var evidence = PerformanceCalculator.Calculate(className, subject, term, data.Input, mastery);
        return await ReportAsync(PerformanceAnalysis, PromptLibrary.PerformanceAnalysisV1, "Computed class figures", evidence,
            evidence.TopicsWeakestFirst.Select(t => t.Topic).ToList(), false, ct);
    }

    public async Task<StepOutcome> DetectGapsAsync(Guid termId, Guid classId, Guid subjectId, CancellationToken ct)
    {
        var (className, subject, term, data) = await LoadAsync(termId, classId, subjectId, ct);
        var evidence = GapDetector.Detect(className, subject, term, data.Input.Threshold, Mastery(data.Input), data.Roster.ToDictionary(r => r.Id, r => r.PseudonymCode));
        if (evidence.Gaps.Count == 0) throw new ConflictException($"No student is below the {evidence.ThresholdPercent:0.#}% gap threshold in any topic.");
        return await ReportAsync(LearningGapDetection, PromptLibrary.LearningGapDetectionV1, "Learning gaps found by the software", evidence,
            evidence.Gaps.Select(g => g.Topic).ToList(), false, ct);
    }

    public async Task<StepOutcome> MonitorAsync(Guid termId, Guid classId, Guid subjectId, CancellationToken ct)
    {
        var rows = await tracking.Visible().Include(i => i.Students).AsNoTracking()
            .Where(i => i.TermId == termId && i.SchoolClassId == classId && i.SubjectId == subjectId && i.Status != InterventionStatus.Planned)
            .OrderBy(i => i.StartDate).ThenBy(i => i.Id).Take(AnalysisReportValidator.MaxPoints).ToListAsync(ct);
        if (rows.Count == 0) throw new ConflictException("No interventions have started for this class and subject, so there is no baseline to compare with.");
        var outcomes = await tracking.OutcomesAsync(rows, ct);
        if (outcomes.Values.All(o => o.Summary.Reassessed == 0)) throw new ConflictException("No student in an intervention has been reassessed yet, so there is no measured change.");

        var topics = await db.Topics.AsNoTracking().Where(t => t.SubjectId == subjectId).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        // Intervention titles are written by teachers and may contain names: the model gets "Group 1" instead.
        var evidence = new ProgressEvidence(
            await db.SchoolClasses.Where(c => c.Id == classId).Select(c => c.Name).FirstAsync(ct),
            await db.Subjects.Where(s => s.Id == subjectId).Select(s => s.Name).FirstAsync(ct),
            InterventionOutcomeCalculator.SameBand,
            rows.Select((r, i) =>
            {
                var s = outcomes[r.Id].Summary;
                return new ProgressItem($"Group {i + 1}", topics.GetValueOrDefault(r.TopicId, ""), s.Students, s.Reassessed, s.AverageChange, s.MedianChange,
                    s.Improved, s.Same, s.Declined, s.NotYetReassessed);
            }).ToList(),
            outcomes.Values.SelectMany(o => o.Summary.Caveats).Distinct().ToList());
        return await ReportAsync(ProgressMonitoring, PromptLibrary.ProgressMonitoringV1, "Measured change after support", evidence,
            evidence.Groups.Select(g => g.Topic).Distinct().ToList(), true, ct);
    }

    private async Task<StepOutcome> ReportAsync(string agent, string prompt, string title, object evidence, IReadOnlyCollection<string> topics, bool noCause, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(evidence, evidence.GetType(), InterventionEvidence.Json);
        var call = await agents.CallAsync(agent, prompt, Prompt(title, evidence),
            raw => AgentText.Read<AnalysisReport>(raw, report => AnalysisReportValidator.Check(report, topics, json, noCause)), ct);
        return Outcome(call, evidence);
    }

    private static StepOutcome Outcome<T>(AgentCallResult<T> call, object evidence) where T : class => call.Value is null
        ? new StepOutcome(StepStatus.Partial, $"{AgentCaller.Problem(call.Status)} The computed figures are still shown.", evidence)
        : new StepOutcome(StepStatus.Succeeded, null, evidence, call.Value);

    private static string Prompt(string title, object evidence) =>
        $"{title} (JSON):\n{JsonSerializer.Serialize(evidence, evidence.GetType(), InterventionEvidence.Json)}\n\nReply with the JSON object only.";

    private static MasteryResult Mastery(MasteryInput input)
    {
        var mastery = MasteryCalculator.Calculate(input);
        return mastery.EnoughData ? mastery : throw new ConflictException(mastery.NotEnoughDataReason!);
    }

    private async Task<(string ClassName, string Subject, string Term, InsightsService.LoadedData Data)> LoadAsync(Guid termId, Guid classId, Guid subjectId, CancellationToken ct)
    {
        var term = await insights.TermAsync(termId, ct);
        var className = await db.SchoolClasses.AsNoTracking().Where(c => c.Id == classId).Select(c => c.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(SchoolClass), classId);
        var subject = await db.Subjects.AsNoTracking().Where(s => s.Id == subjectId).Select(s => s.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Subject), subjectId);
        return (className, subject, TermLabels.Full(term.SessionName, term.Name), await insights.LoadAsync(term, classId, subjectId, ct));
    }
}
