using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Configurations;

/// <summary>The columns of an <see cref="IEditedRecord"/>.</summary>
internal static class EditedRecordConfiguration
{
    /// <summary>
    /// Maps them. The token's default is for the previous release, which does not know the column: a constant, so adding it
    /// to a table with rows is instant.
    /// </summary>
    public static void HasEdits<T>(this EntityTypeBuilder<T> builder) where T : class, IEditedRecord
    {
        builder.Property(r => r.ConcurrencyToken).IsConcurrencyToken().HasDefaultValue(Guid.Empty);
        builder.Property(r => r.UpdatedBy).HasMaxLength(256);
    }
}
