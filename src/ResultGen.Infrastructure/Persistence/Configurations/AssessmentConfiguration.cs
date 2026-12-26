using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResultGen.Core.Assessments;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Infrastructure.Persistence.Configurations;

// Scores and maxima are numeric(5,2): exact decimals from 0.00 to 999.99 (learning note 06).

public sealed class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => new { x.SubjectId, x.Name }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AssessmentComponentConfiguration : IEntityTypeConfiguration<AssessmentComponent>
{
    public void Configure(EntityTypeBuilder<AssessmentComponent> b)
    {
        b.Property(x => x.Code).HasMaxLength(10);
        b.Property(x => x.Name).HasMaxLength(50);
        b.Property(x => x.MaxScore).HasPrecision(5, 2);
        b.HasIndex(x => new { x.SchoolId, x.Code }).IsUnique();
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AssessmentConfiguration : IEntityTypeConfiguration<Assessment>
{
    public void Configure(EntityTypeBuilder<Assessment> b)
    {
        b.Property(x => x.Title).HasMaxLength(100);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.MaxScore).HasPrecision(5, 2);
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => new { x.TermId, x.SchoolClassId, x.SubjectId });

        // At most one CA, one Exam, ... per term, class and subject. Diagnostic assessments are not limited.
        b.HasIndex(x => new { x.TermId, x.SchoolClassId, x.SubjectId, x.ComponentId })
            .IsUnique()
            .HasFilter("\"Kind\" = 'TermComponent'");

        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Term).WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SchoolClass).WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Component).WithMany().HasForeignKey(x => x.ComponentId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Sections).WithOne(s => s.Assessment).HasForeignKey(s => s.AssessmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AssessmentSectionConfiguration : IEntityTypeConfiguration<AssessmentSection>
{
    public void Configure(EntityTypeBuilder<AssessmentSection> b)
    {
        b.Property(x => x.MaxScore).HasPrecision(5, 2);
        b.HasIndex(x => new { x.AssessmentId, x.Order }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.TopicId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Topic).WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SectionScoreConfiguration : IEntityTypeConfiguration<SectionScore>
{
    public void Configure(EntityTypeBuilder<SectionScore> b)
    {
        b.Property(x => x.Score).HasPrecision(5, 2);
        b.HasIndex(x => new { x.SectionId, x.StudentId }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.StudentId);
        b.ToTable(t => t.HasCheckConstraint("CK_SectionScores_Score_NonNegative", "\"Score\" >= 0"));
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AssessmentQuestionConfiguration : IEntityTypeConfiguration<AssessmentQuestion>
{
    public void Configure(EntityTypeBuilder<AssessmentQuestion> b)
    {
        b.Property(x => x.MaxMark).HasPrecision(5, 2);
        b.Property(x => x.Text).HasMaxLength(500);
        b.HasIndex(x => new { x.AssessmentId, x.Number }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Assessment).WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Mapping).WithOne().HasForeignKey<QuestionTopicMapping>(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class QuestionTopicMappingConfiguration : IEntityTypeConfiguration<QuestionTopicMapping>
{
    public void Configure(EntityTypeBuilder<QuestionTopicMapping> b)
    {
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.TopicId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Topic).WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StudentAnswerConfiguration : IEntityTypeConfiguration<StudentAnswer>
{
    public void Configure(EntityTypeBuilder<StudentAnswer> b)
    {
        b.Property(x => x.Mark).HasPrecision(5, 2);
        b.HasIndex(x => new { x.QuestionId, x.StudentId }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.StudentId);
        b.ToTable(t => t.HasCheckConstraint("CK_StudentAnswers_Mark_NonNegative", "\"Mark\" >= 0"));
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Question).WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class GradingSchemeConfiguration : IEntityTypeConfiguration<GradingScheme>
{
    public void Configure(EntityTypeBuilder<GradingScheme> b)
    {
        b.Property(x => x.Name).HasMaxLength(50);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique();

        // One default scheme per school.
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter("\"IsDefault\"").HasDatabaseName("IX_GradingSchemes_SchoolId_Default");
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Bands).WithOne().HasForeignKey(x => x.GradingSchemeId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GradeBandConfiguration : IEntityTypeConfiguration<GradeBand>
{
    public void Configure(EntityTypeBuilder<GradeBand> b)
    {
        b.Property(x => x.MinScore).HasPrecision(5, 2);
        b.Property(x => x.Grade).HasMaxLength(5);
        b.Property(x => x.Remark).HasMaxLength(50);
        b.HasIndex(x => new { x.GradingSchemeId, x.MinScore }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ResultSheetConfiguration : IEntityTypeConfiguration<ResultSheet>
{
    public void Configure(EntityTypeBuilder<ResultSheet> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.ComponentsJson).HasColumnType("jsonb");
        b.Property(x => x.SubjectsJson).HasColumnType("jsonb");
        b.Property(x => x.GradingKeyJson).HasColumnType("jsonb");
        b.HasIndex(x => new { x.TermId, x.SchoolClassId }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Term).WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SchoolClass).WithMany().HasForeignKey(x => x.SchoolClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<GradingScheme>().WithMany().HasForeignKey(x => x.GradingSchemeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StudentSubjectResultConfiguration : IEntityTypeConfiguration<StudentSubjectResult>
{
    public void Configure(EntityTypeBuilder<StudentSubjectResult> b)
    {
        b.Property(x => x.ComponentScoresJson).HasColumnType("jsonb");
        b.Property(x => x.Total).HasPrecision(5, 2);
        b.Property(x => x.Grade).HasMaxLength(5);
        b.Property(x => x.Remark).HasMaxLength(50);
        b.HasIndex(x => new { x.ResultSheetId, x.StudentId, x.SubjectId }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.StudentId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ResultSheet>().WithMany().HasForeignKey(x => x.ResultSheetId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Core.Academic.Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StudentTermSummaryConfiguration : IEntityTypeConfiguration<StudentTermSummary>
{
    public void Configure(EntityTypeBuilder<StudentTermSummary> b)
    {
        b.Property(x => x.GrandTotal).HasPrecision(7, 2);
        b.Property(x => x.Average).HasPrecision(5, 2);
        b.HasIndex(x => new { x.ResultSheetId, x.StudentId }).IsUnique();
        b.HasIndex(x => x.SchoolId);
        b.HasIndex(x => x.StudentId);
        b.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ResultSheet>().WithMany().HasForeignKey(x => x.ResultSheetId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}
