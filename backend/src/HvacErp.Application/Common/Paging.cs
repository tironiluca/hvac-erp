using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Common;

/// <summary>
/// What a list screen asks for: a page, its size, a sort and a free-text search. A list adds its own
/// typed filters in a derived class. Nothing here reaches SQL as text: the sort names a field of the
/// list's <see cref="ListSort{T}"/> whitelist and the rest are values.
/// </summary>
public class PageRequest
{
    /// <summary>Rows per page when the request does not say.</summary>
    public const int DefaultSize = 25;

    /// <summary>The largest page a request may ask for.</summary>
    public const int MaxSize = 100;

    /// <summary>The highest page number accepted (keeps the row offset within range).</summary>
    public const int MaxPage = int.MaxValue / MaxSize;

    /// <summary>1-based page number; a page past the last one is empty, not an error.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Rows per page, 1 to <see cref="MaxSize"/>.</summary>
    public int Size { get; set; } = DefaultSize;

    /// <summary><c>field</c>, <c>field:asc</c> or <c>field:desc</c>, the field one the list allows; empty: the list's default order.</summary>
    public string? Sort { get; set; }

    /// <summary>Free text the list matches against its searchable columns; blank: no search.</summary>
    public string? Search { get; set; }

    /// <summary>The search term trimmed, or null when blank.</summary>
    internal string? SearchTerm => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();

    /// <summary>Refuses a page or size out of range with a <see cref="BusinessRuleException"/> (400).</summary>
    public void EnsureValid()
    {
        if (Page < 1 || Page > MaxPage)
        {
            throw new BusinessRuleException($"Page must be between 1 and {MaxPage}.");
        }

        if (Size < 1 || Size > MaxSize)
        {
            throw new BusinessRuleException($"Page size must be between 1 and {MaxSize}.");
        }
    }
}

/// <summary>One page of a list, with the number of rows matching the request across every page.</summary>
/// <param name="Items">The rows of this page, in the requested order.</param>
/// <param name="Total">Rows matching the search and filters, across every page.</param>
/// <param name="Page">The page returned (1-based).</param>
/// <param name="Size">The page size used.</param>
public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int Size);

/// <summary>
/// The fields a list may be sorted by, each a typed key, plus its default order. Every order ends with
/// the row's id, so rows with equal keys keep one order and no page repeats or skips a row.
/// </summary>
public sealed class ListSort<T>
{
    private readonly Dictionary<string, Func<IQueryable<T>, bool, IOrderedQueryable<T>>> _fields =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Expression<Func<T, int>> _id;
    private readonly string _defaultField;
    private readonly bool _defaultDescending;

    /// <summary>A whitelist whose default order is <paramref name="defaultField"/> (added with <see cref="Add{TKey}"/>), tie-broken by <paramref name="id"/>.</summary>
    public ListSort(Expression<Func<T, int>> id, string defaultField, bool defaultDescending = false)
    {
        _id = id;
        _defaultField = defaultField;
        _defaultDescending = defaultDescending;
    }

    /// <summary>The field names a request may sort by.</summary>
    public IReadOnlyCollection<string> Fields => _fields.Keys;

    /// <summary>Allows sorting by <paramref name="name"/>, ordering on <paramref name="key"/>, a value every row has.</summary>
    public ListSort<T> Add<TKey>(string name, Expression<Func<T, TKey>> key)
    {
        _fields[name] = (query, descending) => descending ? query.OrderByDescending(key) : query.OrderBy(key);
        return this;
    }

    /// <summary>Allows sorting by <paramref name="name"/>: by <paramref name="key"/>, then by <paramref name="then"/> in the same direction.</summary>
    public ListSort<T> Add<TKey, TThen>(string name, Expression<Func<T, TKey>> key, Expression<Func<T, TThen>> then)
    {
        _fields[name] = (query, descending) => descending
            ? query.OrderByDescending(key).ThenByDescending(then)
            : query.OrderBy(key).ThenBy(then);
        return this;
    }

    /// <summary>
    /// Allows sorting by <paramref name="name"/>, a value some rows lack (<paramref name="key"/> is null):
    /// those rows come last in either direction. Postgres alone would put them first when descending,
    /// and the in-memory provider when ascending — the explicit order makes both agree.
    /// Rows with the same value follow <paramref name="within"/>, if given, whichever the direction.
    /// </summary>
    public ListSort<T> AddOptional<TKey>(
        string name, Expression<Func<T, TKey>> key, Func<IOrderedQueryable<T>, IOrderedQueryable<T>>? within = null)
    {
        var missing = Expression.Lambda<Func<T, bool>>(
            Expression.Equal(key.Body, Expression.Constant(null, key.Body.Type)), key.Parameters);
        _fields[name] = (query, descending) =>
        {
            var emptyLast = query.OrderBy(missing);
            var ordered = descending ? emptyLast.ThenByDescending(key) : emptyLast.ThenBy(key);
            return within is null ? ordered : within(ordered);
        };
        return this;
    }

    /// <summary>
    /// Orders <paramref name="query"/> as <paramref name="sort"/> asks (see <see cref="PageRequest.Sort"/>),
    /// or by the default order when it is empty. An unknown field or direction is a
    /// <see cref="BusinessRuleException"/> (400) naming the allowed fields.
    /// </summary>
    public IOrderedQueryable<T> Apply(IQueryable<T> query, string? sort)
    {
        var (field, descending) = Parse(sort);
        if (!_fields.TryGetValue(field, out var order))
        {
            throw new BusinessRuleException(
                $"Cannot sort by '{field}'. Sortable fields: {string.Join(", ", _fields.Keys.Order(StringComparer.Ordinal))}.");
        }

        return order(query, descending).ThenBy(_id);
    }

    private (string Field, bool Descending) Parse(string? sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
        {
            return (_defaultField, _defaultDescending);
        }

        var parts = sort.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
        {
            return (parts[0], false);
        }

        return parts[1].ToLowerInvariant() switch
        {
            "asc" => (parts[0], false),
            "desc" => (parts[0], true),
            _ => throw new BusinessRuleException($"Sort direction must be 'asc' or 'desc', not '{parts[1]}'."),
        };
    }
}

/// <summary>Runs a list query as one page.</summary>
public static class PagingExtensions
{
    /// <summary>
    /// Counts the rows of <paramref name="query"/> (already searched and filtered), then reads the requested
    /// page in the requested order, projected with <paramref name="select"/> in SQL. Validates the request first.
    /// </summary>
    public static async Task<PagedResult<TDto>> ToPageAsync<T, TDto>(
        this IQueryable<T> query,
        PageRequest request,
        ListSort<T> sort,
        Expression<Func<T, TDto>> select,
        CancellationToken cancellationToken = default)
    {
        request.EnsureValid();
        var ordered = sort.Apply(query, request.Sort);

        var total = await query.CountAsync(cancellationToken);
        var items = await ordered
            .Skip((request.Page - 1) * request.Size)
            .Take(request.Size)
            .Select(select)
            .ToListAsync(cancellationToken);

        return new PagedResult<TDto>(items, total, request.Page, request.Size);
    }
}
