using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResultGen.Core.Academic;
using ResultGen.Core.Ai;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Interventions;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Infrastructure.Persistence.Configurations;

public sealed class AIExecutionConfiguration : IEntityTypeConfiguration<AIExecution>
{
    public void Configure(EntityTypeBuilder<AIExecution> b)
    {
        b.Property(x => x.Agent).HasMaxLength(50);
        b.Property(x => x.PromptVersion).HasMaxLength(50);
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.FallbackFromModel).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Error).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.CreatedAt });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AIRecommendation>().WithMany().HasForeignKey(x => x.RecommendationId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<ParentReport>().WithMany().HasForeignKey(x => x.ParentReportId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class AIRecommendationConfiguration : IEntityTypeConfiguration<AIRecommendation>
{
    public void Configure(EntityTypeBuilder<AIRecommendation> b)
    {
        b.Property(x => x.Agent).HasMaxLength(50);
        b.Property(x => x.PromptVersion).HasMaxLength(50);
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.FallbackFromModel).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.OutputJson).HasColumnType("jsonb");
        b.Property(x => x.EditedJson).HasColumnType("jsonb");
        b.Property(x => x.EvidenceJson).HasColumnType("jsonb");
        b.Property(x => x.ReviewNote).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.TermId, x.SchoolClassId, x.SubjectId });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ParentReportConfiguration : IEntityTypeConfiguration<ParentReport>
{
    public void Configure(EntityTypeBuilder<ParentReport> b)
    {
        b.Property(x => x.PromptVersion).HasMaxLength(50);
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.FallbackFromModel).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.OutputJson).HasColumnType("jsonb");
        b.Property(x => x.EditedJson).HasColumnType("jsonb");
        b.Property(x => x.EvidenceJson).HasColumnType("jsonb");
        b.Property(x => x.ReviewNote).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.StudentId, x.TermId });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InterventionConfiguration : IEntityTypeConfiguration<Intervention>
{
    public void Configure(EntityTypeBuilder<Intervention> b)
    {
        b.Property(x => x.Title).HasMaxLength(InterventionTrackingService.MaxTitle);
        b.Property(x => x.Description).HasMaxLength(InterventionTrackingService.MaxDescription);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.Status, x.StartDate });
        b.HasIndex(x => new { x.TermId, x.SchoolClassId, x.SubjectId });
        b.HasIndex(x => x.SourceRecommendationId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ResultGen.Core.Assessments.Topic>().WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AIRecommendation>().WithMany().HasForeignKey(x => x.SourceRecommendationId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(x => x.Students).WithOne().HasForeignKey(x => x.InterventionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class InterventionStudentConfiguration : IEntityTypeConfiguration<InterventionStudent>
{
    public void Configure(EntityTypeBuilder<InterventionStudent> b)
    {
        b.Property(x => x.BaselinePercent).HasPrecision(5, 1);
        b.HasIndex(x => new { x.InterventionId, x.StudentId }).IsUnique();
        b.HasIndex(x => x.StudentId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ScannedSheetConfiguration : IEntityTypeConfiguration<ResultGen.Core.Scans.ScannedSheet>
{
    public void Configure(EntityTypeBuilder<ResultGen.Core.Scans.ScannedSheet> b)
    {
        b.Property(x => x.FileName).HasMaxLength(200);
        b.Property(x => x.ContentType).HasMaxLength(30);
        b.Property(x => x.ReadingJson).HasColumnType("jsonb");
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Assessment).WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AiJobConfiguration : IEntityTypeConfiguration<AiJob>
{
    public void Configure(EntityTypeBuilder<AiJob> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RequestedByRole).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.RequestJson).HasColumnType("jsonb");
        b.Property(x => x.Error).HasMaxLength(1000);
        // The worker's queue scan; small because finished jobs are not Queued or Running.
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.SchoolId, x.RequestedByUserId, x.CreatedAt });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class LearningPathConfiguration : IEntityTypeConfiguration<LearningPath>
{
    public void Configure(EntityTypeBuilder<LearningPath> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Summary).HasMaxLength(600);
        b.Property(x => x.Limitations).HasMaxLength(600);
        b.Property(x => x.PromptVersion).HasMaxLength(50);
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.FallbackFromModel).HasMaxLength(100);
        b.Property(x => x.OutputJson).HasColumnType("jsonb");
        b.Property(x => x.EvidenceJson).HasColumnType("jsonb");
        b.Property(x => x.ReviewNote).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.StudentId, x.TermId, x.SubjectId });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Activities).WithOne().HasForeignKey(x => x.LearningPathId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LearningPathActivityConfiguration : IEntityTypeConfiguration<LearningPathActivity>
{
    public void Configure(EntityTypeBuilder<LearningPathActivity> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Difficulty).HasMaxLength(20);
        b.Property(x => x.Text).HasMaxLength(300);
        b.HasIndex(x => new { x.LearningPathId, x.Week, x.Order });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ResultGen.Core.Assessments.Topic>().WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OrchestrationRunConfiguration : IEntityTypeConfiguration<OrchestrationRun>
{
    public void Configure(EntityTypeBuilder<OrchestrationRun> b)
    {
        b.Property(x => x.Workflow).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.CreatedAt });
        b.HasIndex(x => new { x.Status, x.StartedAt });
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Steps).WithOne().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class OrchestrationStepConfiguration : IEntityTypeConfiguration<OrchestrationStep>
{
    public void Configure(EntityTypeBuilder<OrchestrationStep> b)
    {
        b.Property(x => x.Key).HasMaxLength(50);
        b.Property(x => x.WaitsFor).HasMaxLength(300);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Message).HasMaxLength(1000);
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.FallbackFromModel).HasMaxLength(100);
        b.Property(x => x.PromptVersion).HasMaxLength(50);
        b.Property(x => x.EvidenceJson).HasColumnType("jsonb");
        b.Property(x => x.OutputJson).HasColumnType("jsonb");
        b.Property(x => x.ResultKind).HasMaxLength(30);
        b.HasIndex(x => new { x.RunId, x.Key }).IsUnique();
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
    }
}
