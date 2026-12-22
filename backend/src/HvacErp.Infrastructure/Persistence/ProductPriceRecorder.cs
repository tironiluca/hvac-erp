using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence;

/// <summary>
/// Keeps <see cref="ProductPrice"/> in step with the products: called by every save, so an import or a
/// seed is dated like an edit on the products screen.
/// </summary>
internal static class ProductPriceRecorder
{
    private static readonly string[] PriceColumns =
    [
        nameof(Product.Price), nameof(Product.PricePrepared), nameof(Product.PriceNotPrepared),
        nameof(Product.HydronicPrice), nameof(Product.ExtraPrice),
    ];

    /// <summary>Adds the prices of each new product, and of each product whose prices this save changes.</summary>
    public static void Record(DbContext context, string? changedBy)
    {
        var changed = context.ChangeTracker.Entries<Product>()
            .Where(e => e.State == EntityState.Added
                || (e.State == EntityState.Modified
                    && PriceColumns.Any(c => !Equals(e.Property(c).OriginalValue, e.Property(c).CurrentValue))))
            .Select(e => e.Entity)
            .ToList();
        var now = DateTime.UtcNow;
        foreach (var product in changed)
        {
            context.Add(new ProductPrice
            {
                TenantId = product.TenantId,
                Product = product,
                ValidFrom = now,
                Price = product.Price,
                PricePrepared = product.PricePrepared,
                PriceNotPrepared = product.PriceNotPrepared,
                HydronicPrice = product.HydronicPrice,
                ExtraPrice = product.ExtraPrice,
                ChangedBy = changedBy,
            });
        }
    }
}
