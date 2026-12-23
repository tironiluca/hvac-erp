using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping for <see cref="OutdoorUnitMatrix"/>.</summary>
public class OutdoorUnitMatrixConfiguration : IEntityTypeConfiguration<OutdoorUnitMatrix>
{
    public void Configure(EntityTypeBuilder<OutdoorUnitMatrix> builder)
    {
        builder.ToTable("outdoor_unit_matrices", t => t.HasCheckConstraint("ck_outdoor_unit_matrices_max", "max_indoor_units > 0"));
        builder.Property(m => m.Source).HasMaxLength(300);
        builder.Property(m => m.UpdatedBy).HasMaxLength(256);

        builder.HasIndex(m => m.ProductId).IsUnique();
        builder.HasOne(m => m.Product)
            .WithMany()
            .HasForeignKey(m => m.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>EF Core mapping for <see cref="MatrixIndoorUnit"/>.</summary>
public class MatrixIndoorUnitConfiguration : IEntityTypeConfiguration<MatrixIndoorUnit>
{
    public void Configure(EntityTypeBuilder<MatrixIndoorUnit> builder)
    {
        builder.ToTable("matrix_indoor_units");
        builder.Property(u => u.Size).HasMaxLength(10);

        builder.HasIndex(u => new { u.MatrixId, u.ProductId }).IsUnique();
        builder.HasOne(u => u.Matrix)
            .WithMany(m => m.IndoorUnits)
            .HasForeignKey(u => u.MatrixId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(u => u.Product)
            .WithMany()
            .HasForeignKey(u => u.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>EF Core mapping for <see cref="MatrixCombination"/>.</summary>
public class MatrixCombinationConfiguration : IEntityTypeConfiguration<MatrixCombination>
{
    public void Configure(EntityTypeBuilder<MatrixCombination> builder)
    {
        builder.ToTable("matrix_combinations", t => t.HasCheckConstraint("ck_matrix_combinations_kw", "cooling_kw >= 0 AND heating_kw >= 0"));
        builder.Property(c => c.Sizes).HasMaxLength(250).IsRequired();

        builder.HasIndex(c => new { c.MatrixId, c.Sizes }).IsUnique();
        builder.HasOne(c => c.Matrix)
            .WithMany(m => m.Combinations)
            .HasForeignKey(c => c.MatrixId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
