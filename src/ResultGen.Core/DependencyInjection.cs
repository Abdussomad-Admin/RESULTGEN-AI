using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Dashboard;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core;

public static class DependencyInjection
{
    public static IServiceCollection AddResultGenCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, ServiceLifetime.Singleton);

        services.AddScoped<AcademicSessionService>();
        services.AddScoped<SchoolClassService>();
        services.AddScoped<SubjectService>();
        services.AddScoped<TeacherAssignmentService>();
        services.AddScoped<StudentService>();
        services.AddScoped<EnrollmentService>();
        services.AddScoped<ParentLinkService>();
        services.AddScoped<MyLearningService>();
        services.AddScoped<Insights.StudentProgressService>();
        services.AddScoped<UserService>();
        services.AddScoped<MeService>();
        services.AddScoped<ResultGen.Core.Notifications.NotificationWriter>();
        services.AddScoped<ResultGen.Core.Notifications.NotificationService>();
        services.AddScoped<ResultGen.Core.Assessments.ReleaseService>();
        services.AddScoped<ResultGen.Core.Platform.PlatformService>();
        services.AddScoped<AuditService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<TopicService>();
        services.AddScoped<GradingService>();
        services.AddScoped<AssessmentService>();
        services.AddScoped<ScoreService>();
        services.AddScoped<QuestionService>();
        services.AddScoped<StudentImportService>();
        services.AddScoped<ResultService>();
        services.AddScoped<ReportCardService>();
        services.AddScoped<ResultGen.Core.Insights.InsightsService>();
        services.AddSingleton<ResultGen.Core.Ai.AiRateLimiter>();
        services.AddScoped<ResultGen.Core.Ai.AgentRunner>();
        services.AddScoped<ResultGen.Core.Ai.InterventionService>();
        services.AddScoped<ResultGen.Core.Ai.ParentReportService>();
        services.AddSingleton<ResultGen.Core.Ai.AiJobSignal>();
        services.AddScoped<ResultGen.Core.Ai.AgentCaller>();
        services.AddScoped<ResultGen.Core.Ai.LearningPathService>();
        services.AddScoped<ResultGen.Core.Ai.Orchestration.ClassReviewAgents>();
        services.AddScoped<ResultGen.Core.Ai.Orchestration.OrchestrationService>();
        services.AddScoped<ResultGen.Core.Ai.AiJobService>();
        services.AddScoped<ResultGen.Core.Scans.ScanService>();
        services.AddScoped<ResultGen.Core.Interventions.InterventionTrackingService>();
        services.AddScoped<ResultGen.Core.Dashboard.LearningDashboardService>();
        return services;
    }
}
