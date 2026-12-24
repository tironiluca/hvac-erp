using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Application.Services;

/// <summary>
/// Default <see cref="ISearchService"/>. Text is matched as a case-insensitive substring of
/// <c>lower(column)</c>, which the <c>pg_trgm</c> GIN indexes of migration <c>GlobalSearchIndexes</c>
/// serve; numbers are matched exactly. The tenant and store filters of the context apply as for the lists.
/// </summary>
public partial class SearchService(IAppDbContext context) : ISearchService
{
    /// <summary>The shortest text term searched; trigram indexes need three characters to narrow, two still read well.</summary>
    public const int MinimumLength = 2;

    /// <summary>Longer terms are cut: nothing stored is searched past this.</summary>
    public const int MaximumLength = 100;

    /// <summary>The most matches returned per kind.</summary>
    public const int MaximumLimit = 10;

    private const int DescriptionLength = 160;

    [GeneratedRegex(@"^#?(\d{1,9})(?:/(\d{1,9})(?:\.(\d{1,9}))?)?$")]
    private static partial Regex QuoteNumberPattern();

    public async Task<GlobalSearchDto> SearchAsync(string? term, int limit, CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, MaximumLimit);
        var text = (term ?? string.Empty).Trim();
        if (text.Length > MaximumLength)
        {
            text = text[..MaximumLength];
        }

        var number = QuoteNumberPattern().Match(text);
        var searchesText = text.Length >= MinimumLength;
        var lower = text.ToLowerInvariant();

        var clients = searchesText
            ? await SearchClientsAsync(lower, limit, cancellationToken)
            : Empty<SearchClientHitDto>();
        var quotes = number.Success
            ? await SearchQuotesAsync(number, limit, cancellationToken)
            : Empty<SearchQuoteHitDto>();
        var repairs = searchesText || number.Success
            ? await SearchRepairsAsync(lower, number.Success && !number.Groups[2].Success ? Parse(number.Groups[1]) : null, searchesText, limit, cancellationToken)
            : Empty<SearchRepairHitDto>();

        return new GlobalSearchDto(clients, quotes, repairs);
    }

    private async Task<SearchGroupDto<SearchClientHitDto>> SearchClientsAsync(string term, int limit, CancellationToken cancellationToken)
    {
        var merged = await context.ClientsFormerlyAsync(term, cancellationToken);
        var rows = await context.Clients
            .Where(c =>
                c.FullName.ToLower().Contains(term) ||
                c.Code.ToLower().Contains(term) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                (c.Mobile != null && c.Mobile.ToLower().Contains(term)) ||
                (c.TaxCode != null && c.TaxCode.ToLower().Contains(term)) ||
                merged.Contains(c.Id))
            // The exact code first, then a name or code that starts with the term, then the rest; by name within each.
            .OrderBy(c => c.Code.ToLower() == term ? 0 : c.FullName.ToLower().StartsWith(term) || c.Code.ToLower().StartsWith(term) ? 1 : 2)
            .ThenBy(c => c.FullName)
            .ThenBy(c => c.Id)
            .Take(limit + 1)
            .Select(c => new SearchClientHitDto(c.Id, c.FullName, c.Code, c.City, c.Mobile ?? c.Phone))
            .ToListAsync(cancellationToken);
        return Group(rows, limit);
    }

    private async Task<SearchGroupDto<SearchQuoteHitDto>> SearchQuotesAsync(Match number, int limit, CancellationToken cancellationToken)
    {
        var quoteNumber = Parse(number.Groups[1])!.Value;
        var version = Parse(number.Groups[2]);
        var revision = Parse(number.Groups[3]);
        var query = context.Quotes.Where(q => q.Number == quoteNumber);
        if (version is { } v)
        {
            query = query.Where(q => q.Version == v);
        }
        if (revision is { } r)
        {
            query = query.Where(q => q.Revision == r);
        }

        // A number is unique per store: with several stores in view the newest comes first.
        var rows = await query
            .OrderByDescending(q => q.CreatedAt)
            .ThenByDescending(q => q.Version)
            .ThenByDescending(q => q.Revision)
            .ThenByDescending(q => q.Id)
            .Take(limit + 1)
            .Select(q => new SearchQuoteHitDto(q.Id, q.Number, q.Version, q.Revision, q.Client.FullName, q.CurrentStatus, q.CreatedAt))
            .ToListAsync(cancellationToken);
        return Group(rows, limit);
    }

    private async Task<SearchGroupDto<SearchRepairHitDto>> SearchRepairsAsync(
        string term, int? id, bool searchesText, int limit, CancellationToken cancellationToken)
    {
        var query = context.Repairs.AsQueryable();
        query = (id, searchesText) switch
        {
            ({ } exact, true) => query.Where(r => r.Id == exact || r.Description.ToLower().Contains(term)),
            ({ } exact, false) => query.Where(r => r.Id == exact),
            _ => query.Where(r => r.Description.ToLower().Contains(term)),
        };

        var rows = await query
            .OrderBy(r => r.Id == id ? 0 : 1)
            .ThenByDescending(r => r.InsertedAt)
            .ThenByDescending(r => r.Id)
            .Take(limit + 1)
            .Select(r => new SearchRepairHitDto(r.Id, r.Type, r.Status, r.Client.FullName, r.Description, r.InsertedAt))
            .ToListAsync(cancellationToken);
        return Group(rows.Select(r => r.Description.Length > DescriptionLength ? r with { Description = r.Description[..DescriptionLength] + "…" } : r).ToList(), limit);
    }

    private static int? Parse(Group group) =>
        group.Success && int.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static SearchGroupDto<T> Group<T>(List<T> rows, int limit) =>
        new(rows.Take(limit).ToList(), rows.Count > limit);

    private static SearchGroupDto<T> Empty<T>() => new([], false);
}
