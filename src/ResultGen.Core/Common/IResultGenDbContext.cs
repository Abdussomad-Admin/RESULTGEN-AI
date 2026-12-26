using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Common;

/// <summary>
/// What Core services need from the database. Core uses EF Core's provider-neutral API (DbSet, LINQ);
/// the PostgreSQL-specific setup lives only in Infrastructure (ADR-0002).
/// School-owned sets are filtered to the current school automatically (ADR-0003).
/// </summary>
public interface IResultGenDbContext
{
    DbSet<School> Schools { get; }
    DbSet<AppUser> Users { get; }
    DbSet<ResultGen.Core.Platform.SchoolInvite> SchoolInvites { get; }
    DbSet<SchoolMembership> SchoolMemberships { get; }
    DbSet<AcademicSession> AcademicSessions { get; }
    DbSet<Term> Terms { get; }
    DbSet<SchoolClass> SchoolClasses { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<Student> Students { get; }
    DbSet<Enrollment> Enrollments { get; }
    DbSet<TeacherAssignment> TeacherAssignments { get; }
    DbSet<ParentStudentLink> ParentStudentLinks { get; }
    DbSet<Topic> Topics { get; }
    DbSet<AssessmentComponent> AssessmentComponents { get; }
    DbSet<Assessment> Assessments { get; }
    DbSet<AssessmentSection> AssessmentSections { get; }
    DbSet<SectionScore> SectionScores { get; }
    DbSet<AssessmentQuestion> AssessmentQuestions { get; }
    DbSet<QuestionTopicMapping> QuestionTopicMappings { get; }
    DbSet<StudentAnswer> StudentAnswers { get; }
    DbSet<GradingScheme> GradingSchemes { get; }
    DbSet<GradeBand> GradeBands { get; }
    DbSet<ResultSheet> ResultSheets { get; }
    DbSet<StudentSubjectResult> StudentSubjectResults { get; }
    DbSet<StudentTermSummary> StudentTermSummaries { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<ResultGen.Core.Scans.ScannedSheet> ScannedSheets { get; }
    DbSet<ResultGen.Core.Notifications.Notification> Notifications { get; }
    DbSet<ResultGen.Core.Ai.AIExecution> AIExecutions { get; }
    DbSet<ResultGen.Core.Ai.AIRecommendation> AIRecommendations { get; }
    DbSet<ResultGen.Core.Ai.ParentReport> ParentReports { get; }
    DbSet<ResultGen.Core.Interventions.Intervention> Interventions { get; }
    DbSet<ResultGen.Core.Interventions.InterventionStudent> InterventionStudents { get; }
    DbSet<ResultGen.Core.Ai.AiJob> AiJobs { get; }
    DbSet<ResultGen.Core.Ai.LearningPath> LearningPaths { get; }
    DbSet<ResultGen.Core.Ai.LearningPathActivity> LearningPathActivities { get; }
    DbSet<ResultGen.Core.Ai.Orchestration.OrchestrationRun> OrchestrationRuns { get; }
    DbSet<ResultGen.Core.Ai.Orchestration.OrchestrationStep> OrchestrationSteps { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
