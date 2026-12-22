using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="JobState"/>.</summary>
public class JobStateConfiguration : IEntityTypeConfiguration<JobState>
{
    /// <summary>Longest error kept; a longer one is cut.</summary>
    public const int MaxErrorLength = 2000;

    public void Configure(EntityTypeBuilder<JobState> builder)
    {
        builder.ToTable("jobs", t => t.HasCheckConstraint("ck_jobs_last_outcome", "last_outcome IN ('Succeeded', 'Idle', 'Failed')"));
        builder.HasKey(j => j.Name);
        builder.Property(j => j.Name).HasMaxLength(50);
        builder.Property(j => j.LastOutcome).HasMaxLength(20);
        builder.Property(j => j.LastError).HasMaxLength(MaxErrorLength);
    }
}
