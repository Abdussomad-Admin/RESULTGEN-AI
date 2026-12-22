using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResultGen.Core.Academic;
using ResultGen.Core.Ai;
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
