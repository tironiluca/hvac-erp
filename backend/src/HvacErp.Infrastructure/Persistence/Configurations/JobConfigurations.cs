using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Jobs;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="ScheduledJob"/>.</summary>
public class ScheduledJobConfiguration : IEntityTypeConfiguration<ScheduledJob>
{
    public void Configure(EntityTypeBuilder<ScheduledJob> builder)
    {
        builder.HasKey(j => j.Name);
        builder.Property(j => j.Name).HasMaxLength(100);
        builder.Property(j => j.LockedBy).HasMaxLength(200);
        builder.Property(j => j.LastOutcome).HasMaxLength(20);
        builder.Property(j => j.LastMessage).HasMaxLength(JobSchedule.MaxMessageLength);
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_scheduled_jobs_last_outcome",
            $"last_outcome IS NULL OR last_outcome IN ({string.Join(", ", JobOutcomes.All.Select(o => $"'{o}'"))})"));
    }
}
