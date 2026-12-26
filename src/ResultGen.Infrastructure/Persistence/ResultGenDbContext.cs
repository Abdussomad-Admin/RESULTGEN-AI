using System.Reflection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Infrastructure.Persistence;

public sealed class ResultGenDbContext(DbContextOptions<ResultGenDbContext> options, ITenantContext tenant)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IResultGenDbContext, IDataProtectionKeyContext
{
    public DbSet<School> Schools => Set<School>();
    public DbSet<ResultGen.Core.Platform.SchoolInvite> SchoolInvites => Set<ResultGen.Core.Platform.SchoolInvite>();
    public DbSet<ResultGen.Core.Notifications.Notification> Notifications => Set<ResultGen.Core.Notifications.Notification>();
    public DbSet<ResultGen.Core.Scans.ScannedSheet> ScannedSheets => Set<ResultGen.Core.Scans.ScannedSheet>();
    public DbSet<SchoolMembership> SchoolMemberships => Set<SchoolMembership>();
    public DbSet<AcademicSession> AcademicSessions => Set<AcademicSession>();
    public DbSet<Term> Terms => Set<Term>();
    public DbSet<SchoolClass> SchoolClasses => Set<SchoolClass>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<TeacherAssignment> TeacherAssignments => Set<TeacherAssignment>();
    public DbSet<ParentStudentLink> ParentStudentLinks => Set<ParentStudentLink>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<AssessmentComponent> AssessmentComponents => Set<AssessmentComponent>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<AssessmentSection> AssessmentSections => Set<AssessmentSection>();
    public DbSet<SectionScore> SectionScores => Set<SectionScore>();
    public DbSet<AssessmentQuestion> AssessmentQuestions => Set<AssessmentQuestion>();
    public DbSet<QuestionTopicMapping> QuestionTopicMappings => Set<QuestionTopicMapping>();
    public DbSet<StudentAnswer> StudentAnswers => Set<StudentAnswer>();
    public DbSet<GradingScheme> GradingSchemes => Set<GradingScheme>();
    public DbSet<GradeBand> GradeBands => Set<GradeBand>();
    public DbSet<ResultSheet> ResultSheets => Set<ResultSheet>();
    public DbSet<StudentSubjectResult> StudentSubjectResults => Set<StudentSubjectResult>();
    public DbSet<StudentTermSummary> StudentTermSummaries => Set<StudentTermSummary>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ResultGen.Core.Ai.AIExecution> AIExecutions => Set<ResultGen.Core.Ai.AIExecution>();
    public DbSet<ResultGen.Core.Ai.AIRecommendation> AIRecommendations => Set<ResultGen.Core.Ai.AIRecommendation>();
    public DbSet<ResultGen.Core.Ai.ParentReport> ParentReports => Set<ResultGen.Core.Ai.ParentReport>();
    public DbSet<ResultGen.Core.Interventions.Intervention> Interventions => Set<ResultGen.Core.Interventions.Intervention>();
    public DbSet<ResultGen.Core.Interventions.InterventionStudent> InterventionStudents => Set<ResultGen.Core.Interventions.InterventionStudent>();
    public DbSet<ResultGen.Core.Ai.AiJob> AiJobs => Set<ResultGen.Core.Ai.AiJob>();
    public DbSet<ResultGen.Core.Ai.LearningPath> LearningPaths => Set<ResultGen.Core.Ai.LearningPath>();
    public DbSet<ResultGen.Core.Ai.LearningPathActivity> LearningPathActivities => Set<ResultGen.Core.Ai.LearningPathActivity>();
    public DbSet<ResultGen.Core.Ai.Orchestration.OrchestrationRun> OrchestrationRuns => Set<ResultGen.Core.Ai.Orchestration.OrchestrationRun>();
    public DbSet<ResultGen.Core.Ai.Orchestration.OrchestrationStep> OrchestrationSteps => Set<ResultGen.Core.Ai.Orchestration.OrchestrationStep>();

    /// <summary>The keys behind the sign-in cookie (ADR-0014). They belong to the app, not to a school.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Read by every tenant query filter. Because it is a member of the DbContext, EF Core sends it as a
    /// parameter that is re-evaluated for each query, so one compiled model serves every school.
    /// With no current school it is Guid.Empty, which matches nothing.
    /// </summary>
    public Guid CurrentSchoolId => tenant.SchoolId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ResultGenDbContext).Assembly);

        // One loop gives every school-owned entity the same filter: nothing can be forgotten.
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType) && entityType.BaseType is null)
            {
                ApplyTenantFilterMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, [builder]);
            }
        }
    }

    private static readonly MethodInfo ApplyTenantFilterMethod = typeof(ResultGenDbContext)
        .GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private void ApplyTenantFilter<TEntity>(ModelBuilder builder)
        where TEntity : class, ITenantOwned =>
        builder.Entity<TEntity>().HasQueryFilter(e => e.SchoolId == CurrentSchoolId);
}
