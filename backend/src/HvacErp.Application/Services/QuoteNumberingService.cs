using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IQuoteNumberingService"/>.</summary>
public class QuoteNumberingService(IAppDbContext context) : IQuoteNumberingService
{
    public async Task AssignNumberingAsync(Quote quote, CancellationToken cancellationToken = default)
    {
        var externalProductId = quote.Products
            .FirstOrDefault(p => p.Role == ProductRole.ExternalUnit)?.ProductId;

        // Numbers, versions and revisions run per store: a client quoted in two stores has two series.
        if (quote.StoreId == 0)
        {
            quote.StoreId = context.Tenant.RequireStoreId();
        }

        var existingForClient = await context.Quotes
            .Where(q => q.StoreId == quote.StoreId && q.ClientId == quote.ClientId)
            .Include(q => q.Products)
            .ToListAsync(cancellationToken);

        if (existingForClient.Count == 0)
        {
            await AssignNewNumberAsync(quote, cancellationToken);
            return;
        }

        // Several of the client's quotes can hold the unit (a version or a duplicate of another): the
        // latest number and version is the one being revised.
        var sameExternalUnit = externalProductId is not null
            ? existingForClient
                .OrderByDescending(q => q.Number)
                .ThenByDescending(q => q.Version)
                .ThenByDescending(q => q.Revision)
                .FirstOrDefault(q =>
                    q.Products.Any(p => p.Role == ProductRole.ExternalUnit && p.ProductId == externalProductId))
            : null;

        if (sameExternalUnit is not null)
        {
            quote.Number = sameExternalUnit.Number;
            quote.Version = sameExternalUnit.Version;
            quote.Revision = existingForClient
                .Where(q => q.Number == sameExternalUnit.Number && q.Version == sameExternalUnit.Version)
                .Max(q => q.Revision) + 1;
            quote.ParentQuoteId ??= sameExternalUnit.ParentQuoteId ?? sameExternalUnit.Id;
            return;
        }

        var latest = existingForClient
            .OrderByDescending(q => q.Number)
            .ThenByDescending(q => q.Version)
            .First();

        quote.Number = latest.Number;
        quote.Version = existingForClient.Where(q => q.Number == latest.Number).Max(q => q.Version) + 1;
        quote.Revision = 0;
        quote.ParentQuoteId ??= latest.ParentQuoteId ?? latest.Id;
    }

    public async Task AssignRevisionAsync(Quote copy, Quote source, CancellationToken cancellationToken = default)
    {
        copy.Number = source.Number;
        copy.Version = source.Version;
        copy.Revision = await Series(source).Where(q => q.Version == source.Version).MaxAsync(q => q.Revision, cancellationToken) + 1;
        copy.ParentQuoteId = source.ParentQuoteId ?? source.Id;
    }

    public async Task AssignVersionAsync(Quote copy, Quote source, CancellationToken cancellationToken = default)
    {
        copy.Number = source.Number;
        copy.Version = await Series(source).MaxAsync(q => q.Version, cancellationToken) + 1;
        copy.Revision = 0;
        copy.ParentQuoteId = source.ParentQuoteId ?? source.Id;
    }

    public async Task AssignNewNumberAsync(Quote quote, CancellationToken cancellationToken = default)
    {
        var maxNumber = await context.Quotes
            .Where(q => q.StoreId == quote.StoreId)
            .Select(q => (int?)q.Number)
            .MaxAsync(cancellationToken) ?? 0;
        quote.Number = maxNumber + 1;
        quote.Version = 1;
        quote.Revision = 0;
    }

    /// <summary>Every version and revision under the source's number, in its store.</summary>
    private IQueryable<Quote> Series(Quote source) =>
        context.Quotes.Where(q => q.StoreId == source.StoreId && q.Number == source.Number);
}
