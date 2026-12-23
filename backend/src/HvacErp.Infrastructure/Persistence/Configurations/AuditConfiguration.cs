using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="AuditEntry"/>.</summary>
public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.Property(e => e.UserId).HasMaxLength(AuditEntry.UserMaxLength);
        builder.Property(e => e.UserName).HasMaxLength(AuditEntry.UserMaxLength);
        builder.Property(e => e.Entity).HasMaxLength(AuditEntry.EntityMaxLength).IsRequired();
        builder.Property(e => e.EntityKey).HasMaxLength(AuditEntry.EntityKeyMaxLength).IsRequired();
        builder.Property(e => e.Action).HasMaxLength(AuditEntry.ActionMaxLength).IsRequired();
        builder.Property(e => e.Changes).HasColumnType("jsonb").IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("ck_audit_entries_action", "action IN ('Created', 'Updated', 'Deleted', 'Exported', 'Merged')"));

        // The log's default order (newest first), and one record's history.
        builder.HasIndex(e => new { e.TenantId, e.At, e.Id });
        builder.HasIndex(e => new { e.TenantId, e.Entity, e.EntityKey, e.At });
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(e => e.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
