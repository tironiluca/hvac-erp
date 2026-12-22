using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Common;

/// <summary>
/// Which installers, operators, client sources, products, service items, extra types and structural lookup codes (VAT option, quote
/// department, repair status, day slot) a record may be given — the server side of the
/// pickers' rule. Each must exist (404), and one newly put on the record must be active (400); one the
/// record already names may stay, so retiring an entry never blocks editing the records that name it.
/// An installer who works for one store is offered only on that store's records.
/// </summary>
public static class OfferedReferences
{
    /// <summary>
    /// Checks the installers of <paramref name="ids"/> that <paramref name="current"/> does not already hold,
    /// for a record of the store <paramref name="storeId"/> (null: the record is of no store in particular).
    /// </summary>
    public static async Task EnsureOfferedInstallersAsync(
        this IAppDbContext context, IEnumerable<int> ids, IEnumerable<int> current, int? storeId, CancellationToken cancellationToken)
    {
        var added = ids.Distinct().Except(current).ToList();
        if (added.Count == 0)
        {
            return;
        }

        var found = await context.Installers.Where(i => added.Contains(i.Id))
            .Select(i => new { Offered = new Offered(i.Id, i.Name, i.Active), i.StoreId })
            .ToListAsync(cancellationToken);
        EnsureActive(nameof(Installer), added, found.ConvertAll(i => i.Offered));

        var elsewhere = found.Where(i => storeId is not null && i.StoreId is not null && i.StoreId != storeId)
            .Select(i => $"'{i.Offered.Name}'").ToList();
        if (elsewhere.Count > 0)
        {
            throw new BusinessRuleException(
                $"{string.Join(", ", elsewhere)} {(elsewhere.Count == 1 ? "works" : "work")} for another store, so cannot be newly assigned here.");
        }
    }

    /// <summary>One installer, unless it is <paramref name="current"/> or none; <paramref name="storeId"/> as above.</summary>
    public static Task EnsureOfferedInstallerAsync(
        this IAppDbContext context, int? id, int? current, int? storeId, CancellationToken cancellationToken) =>
        id is { } installerId && installerId != current
            ? context.EnsureOfferedInstallersAsync([installerId], [], storeId, cancellationToken)
            : Task.CompletedTask;

    /// <summary>An operator, unless it is <paramref name="current"/> or none.</summary>
    public static async Task EnsureOfferedOperatorAsync(
        this IAppDbContext context, int? id, int? current, CancellationToken cancellationToken)
    {
        if (id is not { } operatorId || operatorId == current)
        {
            return;
        }

        var op = await context.Operators.Where(o => o.Id == operatorId)
            .Select(o => new { o.Name, o.Active })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Operator), operatorId);
        if (!op.Active)
        {
            throw new BusinessRuleException($"'{op.Name}' is no longer active, so cannot be chosen as the operator.");
        }
    }

    /// <summary>A client source, unless it is <paramref name="current"/> or none.</summary>
    public static async Task EnsureOfferedClientSourceAsync(
        this IAppDbContext context, int? id, int? current, CancellationToken cancellationToken)
    {
        if (id is not { } sourceId || sourceId == current)
        {
            return;
        }

        var source = await context.ClientSources.Where(s => s.Id == sourceId)
            .Select(s => new { s.Description, s.Active })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(ClientSource), sourceId);
        if (!source.Active)
        {
            throw new BusinessRuleException($"'{source.Description}' is no longer active, so cannot be chosen as a client source.");
        }
    }

    /// <summary>
    /// Checks the service items of <paramref name="ids"/> (a quote's or repair's lines) that
    /// <paramref name="current"/> does not already hold.
    /// </summary>
    public static async Task EnsureOfferedServiceItemsAsync(
        this IAppDbContext context, IEnumerable<int> ids, IEnumerable<int> current, CancellationToken cancellationToken)
    {
        var added = ids.Distinct().Except(current).ToList();
        if (added.Count == 0)
        {
            return;
        }

        var found = await context.ServiceItems.Where(s => added.Contains(s.Id))
            .Select(s => new Offered(s.Id, s.Name, s.Active))
            .ToListAsync(cancellationToken);
        EnsureActive(nameof(ServiceItem), added, found);
    }

    /// <summary>
    /// Checks the products of <paramref name="ids"/> (a quote's units) that <paramref name="current"/>
    /// does not already hold.
    /// </summary>
    public static async Task EnsureOfferedProductsAsync(
        this IAppDbContext context, IEnumerable<int> ids, IEnumerable<int> current, CancellationToken cancellationToken)
    {
        var added = ids.Distinct().Except(current).ToList();
        if (added.Count == 0)
        {
            return;
        }

        var found = await context.Products.Where(p => added.Contains(p.Id))
            .Select(p => new Offered(p.Id, p.Brand + " " + p.Model, p.Active))
            .ToListAsync(cancellationToken);
        EnsureActive(nameof(Product), added, found);
    }

    /// <summary>
    /// Checks the extra types of <paramref name="ids"/> (a quote's extras) that <paramref name="current"/>
    /// does not already hold.
    /// </summary>
    public static async Task EnsureOfferedExtraTypesAsync(
        this IAppDbContext context, IEnumerable<int> ids, IEnumerable<int> current, CancellationToken cancellationToken)
    {
        var added = ids.Distinct().Except(current).ToList();
        if (added.Count == 0)
        {
            return;
        }

        var found = await context.ExtraTypes.Where(e => added.Contains(e.Id))
            .Select(e => new Offered(e.Id, e.Label, e.Active))
            .ToListAsync(cancellationToken);
        EnsureActive(nameof(ExtraType), added, found);
    }

    /// <summary>
    /// A structural lookup code (<paramref name="rows"/>: e.g. the VAT options), unless it is <paramref name="current"/>:
    /// 400 when no row has it or the row is retired. <paramref name="what"/> names it in the message.
    /// </summary>
    public static async Task EnsureOfferedCodeAsync<T>(
        this IQueryable<T> rows, string code, string? current, string what, CancellationToken cancellationToken)
        where T : LookupBase
    {
        if (code == current)
        {
            return;
        }

        var active = await rows.Where(r => r.Code == code).Select(r => (bool?)r.Active).FirstOrDefaultAsync(cancellationToken);
        if (active is null)
        {
            throw new BusinessRuleException($"'{code}' is not a {what}.");
        }
        if (active is false)
        {
            throw new BusinessRuleException($"'{code}' is no longer offered, so cannot be newly chosen as the {what}.");
        }
    }

    private sealed record Offered(int Id, string Name, bool Active);

    /// <summary>404 for an id not found, then 400 naming every retired one.</summary>
    private static void EnsureActive(string entity, IEnumerable<int> added, IReadOnlyCollection<Offered> found)
    {
        foreach (var id in added.Where(id => found.All(f => f.Id != id)))
        {
            throw new NotFoundException(entity, id);
        }

        var retired = found.Where(f => !f.Active).Select(f => $"'{f.Name}'").ToList();
        if (retired.Count > 0)
        {
            throw new BusinessRuleException(
                $"{string.Join(", ", retired)} {(retired.Count == 1 ? "is" : "are")} no longer active, so cannot be newly assigned.");
        }
    }
}
