using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="TenantBranding"/>.</summary>
public class TenantBrandingConfiguration : IEntityTypeConfiguration<TenantBranding>
{
    public void Configure(EntityTypeBuilder<TenantBranding> builder)
    {
        builder.Property(b => b.PrimarySeed).HasMaxLength(9).IsRequired();
        builder.Property(b => b.TertiarySeed).HasMaxLength(9).IsRequired();
        builder.Property(b => b.NeutralSeed).HasMaxLength(9).IsRequired();
        builder.Property(b => b.PortalTitle).HasMaxLength(200).IsRequired();
        builder.Property(b => b.LogoUrl).HasMaxLength(500);
        builder.Property(b => b.LogoDarkUrl).HasMaxLength(500);
        builder.Property(b => b.FaviconUrl).HasMaxLength(500);
        builder.Property(b => b.UpdatedBy).HasMaxLength(200);

        // One look per company.
        builder.HasIndex(b => b.TenantId).IsUnique();
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(b => b.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core mapping for <see cref="TenantErpConnection"/>.</summary>
public class TenantErpConnectionConfiguration : IEntityTypeConfiguration<TenantErpConnection>
{
    public void Configure(EntityTypeBuilder<TenantErpConnection> builder)
    {
        builder.Property(c => c.Provider).HasMaxLength(30).IsRequired();
        builder.Property(c => c.BaseUrl).HasMaxLength(TenantErpConnection.BaseUrlMaxLength).IsRequired();
        builder.Property(c => c.ApiKeyHeader).HasMaxLength(TenantErpConnection.ApiKeyHeaderMaxLength).IsRequired();
        // Ciphertext of a key of at most ApiKeyMaxLength characters, base64 with its nonce and tag.
        builder.Property(c => c.ApiKeyProtected).HasMaxLength(2000);
        builder.Property(c => c.UpdatedBy).HasMaxLength(200);

        // One connection per company.
        builder.HasIndex(c => c.TenantId).IsUnique();
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(c => c.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core mapping for <see cref="InstallationTimes"/>.</summary>
public class InstallationTimesConfiguration : IEntityTypeConfiguration<InstallationTimes>
{
    public void Configure(EntityTypeBuilder<InstallationTimes> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_installation_times_hours",
            "outdoor_unit_hours >= 0 AND indoor_unit_hours >= 0 AND prepared_indoor_unit_hours >= 0 AND air_outlet_hours >= 0 " +
            "AND hours_per_day > 0 AND hours_per_day <= 24"));
        builder.Property(t => t.UpdatedBy).HasMaxLength(256);

        // One set of times per company.
        builder.HasIndex(t => t.TenantId).IsUnique();
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(t => t.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core mapping for <see cref="AttentionLimits"/>.</summary>
public class AttentionLimitsConfiguration : IEntityTypeConfiguration<AttentionLimits>
{
    public void Configure(EntityTypeBuilder<AttentionLimits> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_attention_limits_range",
            "idle_quote_days > 0 AND quote_days > idle_quote_days AND appointment_days > 0 AND stalled_export_hours > 0"));
        builder.Property(l => l.UpdatedBy).HasMaxLength(256);

        // One set of limits per company.
        builder.HasIndex(l => l.TenantId).IsUnique();
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(l => l.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
