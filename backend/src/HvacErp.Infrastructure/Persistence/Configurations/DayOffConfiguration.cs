using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="DayOff"/>.</summary>
public class DayOffConfiguration : IEntityTypeConfiguration<DayOff>
{
    /// <summary>A closure has a name and leave has none; only a closure comes back every year.</summary>
    private const string KindRule = "(installer_id IS NULL) = (name IS NOT NULL) AND (installer_id IS NULL OR NOT every_year)";

    /// <summary>Half a day is half of one day.</summary>
    private const string DaysRule = "last_day >= first_day AND (slot IS NULL OR (slot IN ('Morning', 'Afternoon') AND last_day = first_day))";

    public void Configure(EntityTypeBuilder<DayOff> builder)
    {
        builder.ToTable("days_off", t =>
        {
            t.HasCheckConstraint("ck_days_off_kind", KindRule);
            t.HasCheckConstraint("ck_days_off_days", DaysRule);
        });
        builder.Property(d => d.Name).HasMaxLength(DayOff.NameMaxLength);
        builder.Property(d => d.Slot).HasMaxLength(30);
        builder.Property(d => d.UpdatedBy).HasMaxLength(256);

        // The list's default order.
        builder.HasIndex(d => new { d.TenantId, d.FirstDay, d.Id });

        // An installer no record names may be deleted; their leave goes with them.
        builder.HasOne(d => d.Installer).WithMany().HasForeignKey(d => d.InstallerId).OnDelete(DeleteBehavior.Cascade);
    }
}
