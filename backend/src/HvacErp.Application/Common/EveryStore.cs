using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Common;

/// <summary>For what must cover every store of the company.</summary>
internal static class EveryStore
{
    /// <summary>
    /// Store-owned records are filtered to the caller's stores: from a narrower view some would silently be missed, so
    /// it is refused instead.
    /// </summary>
    /// <param name="what">What covers every store, as the start of the sentence (<c>A client's data export</c>).</param>
    public static async Task EnsureEveryStoreAsync(this IAppDbContext context, string what, CancellationToken cancellationToken)
    {
        var stores = await context.Stores.Select(s => s.Id).ToListAsync(cancellationToken);
        var missing = stores.Except(context.Tenant.StoreIds).Count();
        if (missing > 0)
        {
            throw new BusinessRuleException(
                $"{what} covers every store, and {missing} of the company's {stores.Count} stores are outside your current view. Work across all stores, with access to each, and try again.");
        }
    }
}
