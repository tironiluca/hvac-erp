using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="Appointment"/>: one table, a class per <c>type</c>.</summary>
public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    /// <summary>
    /// What each type must have. A new type is added here and in a migration, a release before anything writes it.
    /// </summary>
    private const string TypeRule =
        "(type = 'Installation' AND quote_id IS NOT NULL AND repair_id IS NULL AND slot IS NOT NULL) " +
        "OR (type = 'Repair' AND repair_id IS NOT NULL AND quote_id IS NULL) " +
        "OR (type = 'Block' AND quote_id IS NULL AND repair_id IS NULL AND slot IS NOT NULL)";

    /// <summary>A length is for what goes on past its first time band; 28 half-days are <see cref="PlannedTime.MaxDays"/>.</summary>
    private const string LengthRule = "half_days IS NULL OR (slot IS NOT NULL AND half_days BETWEEN 2 AND 28)";

    /// <summary>What was not done says why, and nothing else does.</summary>
    private const string StatusRule =
        "status IN ('Planned', 'EnRoute', 'InProgress', 'Done', 'NotDone') AND (status = 'NotDone') = (status_reason IS NOT NULL)";

    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("appointments", t =>
        {
            t.HasCheckConstraint("ck_appointments_type", TypeRule);
            t.HasCheckConstraint("ck_appointments_half_days", LengthRule);
            t.HasCheckConstraint("ck_appointments_status", StatusRule);
        });
        builder.HasDiscriminator<string>("Type")
            .HasValue<ScheduledInstallation>(AppointmentTypeCodes.Installation)
            .HasValue<RepairScheduleEntry>(AppointmentTypeCodes.Repair)
            .HasValue<TimeBlock>(AppointmentTypeCodes.Block)
            // A type of a later release, met after a rollback, is left out rather than an error.
            .IsComplete(false);
        builder.Property<string>("Type").HasMaxLength(20).IsRequired();

        builder.Property(a => a.Slot).HasMaxLength(30);
        // The installation list's default order (by date, within the company), the calendar's window and who is booked on a day.
        builder.HasIndex(a => new { a.TenantId, a.Date, a.Id });
        builder.Property(a => a.Notes).HasMaxLength(2000);
        builder.Property(a => a.UpdatedBy).HasMaxLength(256);
        // The default is for the previous release, which does not know the column.
        builder.Property(a => a.Status).HasMaxLength(20).IsRequired().HasDefaultValue(AppointmentStatusCodes.Planned);
        builder.Property(a => a.StatusReason).HasMaxLength(Appointment.StatusReasonMaxLength);
        builder.Ignore(a => a.IsOver);

        // Optimistic-concurrency guard for the shared calendar: EF appends the last-known token to
        // the UPDATE's WHERE clause, so a racing save (0 rows affected) throws DbUpdateConcurrencyException.
        builder.Property(a => a.ConcurrencyToken).IsConcurrencyToken();

        builder.HasOne<DaySlot>().WithMany().HasForeignKey(a => a.Slot).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Installers)
            .WithOne(i => i.Appointment)
            .HasForeignKey(i => i.AppointmentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>EF Core mapping for what <see cref="ScheduledInstallation"/> adds.</summary>
public class ScheduledInstallationConfiguration : IEntityTypeConfiguration<ScheduledInstallation>
{
    public void Configure(EntityTypeBuilder<ScheduledInstallation> builder) =>
        builder.Property(s => s.FloorPlanSketchJson).HasColumnType("jsonb");
}

/// <summary>EF Core mapping for <see cref="AppointmentInstaller"/>.</summary>
public class AppointmentInstallerConfiguration : IEntityTypeConfiguration<AppointmentInstaller>
{
    public void Configure(EntityTypeBuilder<AppointmentInstaller> builder)
    {
        builder.HasKey(i => new { i.AppointmentId, i.InstallerId });

        builder.HasOne(i => i.Installer)
            .WithMany()
            .HasForeignKey(i => i.InstallerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
