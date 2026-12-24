using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="ClientFormerCode"/>.</summary>
public class ClientFormerCodeConfiguration : IEntityTypeConfiguration<ClientFormerCode>
{
    public void Configure(EntityTypeBuilder<ClientFormerCode> builder)
    {
        builder.ToTable("client_former_codes");
        builder.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
        builder.Property(c => c.Code).HasMaxLength(20).IsRequired();
        builder.Property(c => c.MergedBy).HasMaxLength(256);
        builder.HasOne(c => c.Client).WithMany().HasForeignKey(c => c.ClientId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>EF Core mapping for <see cref="ClientDistinction"/>.</summary>
public class ClientDistinctionConfiguration : IEntityTypeConfiguration<ClientDistinction>
{
    public void Configure(EntityTypeBuilder<ClientDistinction> builder)
    {
        builder.ToTable("client_distinctions", t => t.HasCheckConstraint("ck_client_distinctions_order", "first_client_id < second_client_id"));
        builder.HasIndex(d => new { d.FirstClientId, d.SecondClientId }).IsUnique();
        builder.Property(d => d.MarkedBy).HasMaxLength(256);
        builder.HasOne(d => d.FirstClient).WithMany().HasForeignKey(d => d.FirstClientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(d => d.SecondClient).WithMany().HasForeignKey(d => d.SecondClientId).OnDelete(DeleteBehavior.Cascade);
    }
}
