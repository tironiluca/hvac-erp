using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IClientMergeService"/> over EF Core.</summary>
public class ClientMergeService(IAppDbContext context, IClientService clients, ICurrentUser currentUser, TimeProvider time) : IClientMergeService
{
    /// <summary>A number or address of more clients than this is an office's or an administrator's, and says nothing.</summary>
    private const int MaxSharing = 5;

    /// <inheritdoc />
    public async Task<PagedResult<ClientDuplicateDto>> ListDuplicatesAsync(PageRequest request, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("review duplicate clients", UserRole.Admin);
        request.EnsureValid();

        var all = await context.Clients.AsNoTracking()
            .OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.FullName, c.TaxCode, c.Phone, c.Mobile, c.Email })
            .ToListAsync(cancellationToken);
        var known = all.ToDictionary(c => c.Id, c => new Keys(c.FullName, ContactKeys.TaxCode(c.TaxCode)));

        var pairs = new Dictionary<(int First, int Second), SortedSet<ClientMatchField>>();
        void Add(ClientMatchField field, IEnumerable<(int Id, string? Key)> keys)
        {
            foreach (var group in keys.Where(k => k.Key is not null).Distinct().GroupBy(k => k.Key, k => k.Id))
            {
                var ids = group.ToList();
                var many = ids.Count > MaxSharing;
                if (many && field != ClientMatchField.TaxCode) continue;
                // Many with one tax code: each is shown with the first, not with every other.
                for (var i = 0; i < (many ? 1 : ids.Count); i++)
                {
                    foreach (var second in ids.Skip(i + 1))
                    {
                        var pair = (ids[i], second);
                        if (!pairs.TryGetValue(pair, out var same)) pairs[pair] = same = [];
                        same.Add(field);
                    }
                }
            }
        }
        Add(ClientMatchField.TaxCode, all.Select(c => (c.Id, known[c.Id].TaxCode)));
        Add(ClientMatchField.Phone, all.SelectMany(c => new[] { (c.Id, ContactKeys.Phone(c.Phone)), (c.Id, ContactKeys.Phone(c.Mobile)) }));
        Add(ClientMatchField.Email, all.Select(c => (c.Id, ContactKeys.Email(c.Email))));

        var different = (await context.ClientDistinctions.AsNoTracking()
            .Select(d => new { d.FirstClientId, d.SecondClientId })
            .ToListAsync(cancellationToken)).Select(d => (d.FirstClientId, d.SecondClientId)).ToHashSet();
        var found = pairs
            .Where(p => !different.Contains(p.Key) && !DifferentTaxCodes(known[p.Key.First].TaxCode, known[p.Key.Second].TaxCode))
            .OrderByDescending(p => p.Value.Contains(ClientMatchField.TaxCode))
            .ThenByDescending(p => p.Value.Count)
            .ThenBy(p => known[p.Key.First].Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Key.First).ThenBy(p => p.Key.Second)
            .ToList();

        var page = found.Skip((request.Page - 1) * request.Size).Take(request.Size).ToList();
        var ids = page.SelectMany(p => new[] { p.Key.First, p.Key.Second }).Distinct().ToList();
        var shown = await context.Clients.Where(c => ids.Contains(c.Id)).Select(ClientService.ToDto).ToDictionaryAsync(c => c.Id, cancellationToken);
        return new PagedResult<ClientDuplicateDto>(
            // One of them may have been deleted since the first query.
            [.. page.Where(p => shown.ContainsKey(p.Key.First) && shown.ContainsKey(p.Key.Second)).Select(p => new ClientDuplicateDto(
                shown[p.Key.First], shown[p.Key.Second], [.. p.Value], p.Value.Contains(ClientMatchField.TaxCode)))],
            found.Count, request.Page, request.Size);
    }

    /// <inheritdoc />
    public async Task SetDistinctAsync(SetClientsDistinctRequest request, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("review duplicate clients", UserRole.Admin);
        EnsureTwo(request.FirstId, request.SecondId);
        var (first, second) = (Math.Min(request.FirstId, request.SecondId), Math.Max(request.FirstId, request.SecondId));
        foreach (var id in new[] { first, second })
        {
            if (!await context.Clients.AnyAsync(c => c.Id == id, cancellationToken)) throw new NotFoundException(nameof(Client), id);
        }

        var marked = await context.ClientDistinctions
            .FirstOrDefaultAsync(d => d.FirstClientId == first && d.SecondClientId == second, cancellationToken);
        if (request.Distinct == marked is not null) return;
        if (marked is not null)
        {
            context.ClientDistinctions.Remove(marked);
        }
        else
        {
            context.ClientDistinctions.Add(new ClientDistinction
            {
                FirstClientId = first,
                SecondClientId = second,
                MarkedAt = time.GetUtcNow().UtcDateTime,
                MarkedBy = Cut(currentUser.Name),
            });
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientMergePreviewDto> PreviewAsync(int keepId, int removeId, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("merge clients", UserRole.Admin);
        EnsureTwo(keepId, removeId);
        var keep = await clients.GetByIdAsync(keepId, cancellationToken);
        var remove = await clients.GetByIdAsync(removeId, cancellationToken);
        await context.EnsureEveryStoreAsync("Merging clients", cancellationToken);

        return new ClientMergePreviewDto(
            await SideAsync(keep, cancellationToken),
            await SideAsync(remove, cancellationToken),
            await ObstaclesAsync(keep.TaxCode, removeId, remove.TaxCode, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ClientDto> MergeAsync(int keepId, MergeClientsRequest request, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("merge clients", UserRole.Admin);
        EnsureTwo(keepId, request.RemoveId);
        await using var transaction = await context.BeginExclusiveAsync(
            ExclusiveScope.ClientMerges, context.Tenant.RequireTenantId(), cancellationToken);

        var keep = await FindAsync(keepId, cancellationToken);
        var remove = await FindAsync(request.RemoveId, cancellationToken);
        await context.EnsureEveryStoreAsync("Merging clients", cancellationToken);
        keep.EnsureUnchangedSince(request.KeepVersion);
        remove.EnsureUnchangedSince(request.RemoveVersion);
        // Judged on the clients as they are, not as they will be: a tax code is not settled by picking one of two.
        if (await ObstaclesAsync(keep.TaxCode, remove.Id, remove.TaxCode, cancellationToken) is { Count: > 0 } obstacles)
        {
            throw new BusinessRuleException(string.Join(" ", obstacles.Select(o => Explain(o, remove))));
        }

        var by = currentUser.Name;
        Take(request.Take ?? [], keep, remove);

        var quotes = await context.Quotes.Where(q => q.ClientId == remove.Id).ToListAsync(cancellationToken);
        quotes.ForEach(q => { q.ClientId = keep.Id; q.Touch(by); });
        var repairs = await context.Repairs.Where(r => r.ClientId == remove.Id).ToListAsync(cancellationToken);
        repairs.ForEach(r => { r.ClientId = keep.Id; r.Touch(by); });
        var referred = await context.Clients.Where(c => c.ReferredByClientId == remove.Id && c.Id != keep.Id).ToListAsync(cancellationToken);
        referred.ForEach(c => { c.ReferredByClientId = keep.Id; c.Touch(by); });
        // Nobody refers themselves.
        if (keep.ReferredByClientId == remove.Id) keep.ReferredByClientId = null;
        keep.Touch(by);

        var at = time.GetUtcNow().UtcDateTime;
        var formerCodes = await context.ClientFormerCodes.Where(c => c.ClientId == remove.Id).ToListAsync(cancellationToken);
        formerCodes.ForEach(c => c.ClientId = keep.Id);
        context.ClientFormerCodes.Add(new ClientFormerCode { ClientId = keep.Id, Code = remove.Code, MergedAt = at, MergedBy = Cut(by) });
        // Beside the entry of the client that goes, which has all it held: what became of it.
        context.AuditEntries.Add(new AuditEntry
        {
            At = at,
            UserId = Cut(currentUser.Id),
            UserName = Cut(by),
            Entity = nameof(Client),
            EntityKey = keep.Id.ToString(CultureInfo.InvariantCulture),
            Action = AuditActions.Merged,
            Changes = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["Client"] = new { old = $"{remove.Code} {remove.FullName}", @new = $"{keep.Code} {keep.FullName}" },
                ["Quotes"] = new { @new = quotes.Count },
                ["Repairs"] = new { @new = repairs.Count },
                ["Referred"] = new { @new = referred.Count },
            }),
        });
        context.Clients.Remove(remove);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is DbException { SqlState: ForeignKeyViolation })
        {
            throw new ConflictException(
                "One of the two clients, or a quote or repair of theirs, changed while they were being merged, so nothing was merged. Compare them again.");
        }
        await transaction.CommitAsync(cancellationToken);
        return await clients.GetByIdAsync(keep.Id, cancellationToken);
    }

    /// <summary>A quote or repair was entered for the client that goes, after its records were read.</summary>
    private const string ForeignKeyViolation = "23503";

    private sealed record Keys(string Name, string? TaxCode);

    private async Task<Client> FindAsync(int id, CancellationToken cancellationToken) =>
        await context.Clients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new NotFoundException(nameof(Client), id);

    private async Task<ClientMergeSideDto> SideAsync(ClientDto client, CancellationToken cancellationToken) => new(
        client,
        await context.Clients.Where(c => c.Id == client.ReferredByClientId).Select(c => c.FullName).FirstOrDefaultAsync(cancellationToken),
        await context.Quotes.CountAsync(q => q.ClientId == client.Id, cancellationToken),
        await context.Repairs.CountAsync(r => r.ClientId == client.Id, cancellationToken),
        await context.Clients.CountAsync(c => c.ReferredByClientId == client.Id, cancellationToken));

    private async Task<IReadOnlyList<ClientMergeObstacle>> ObstaclesAsync(
        string? keepTaxCode, int removeId, string? removeTaxCode, CancellationToken cancellationToken)
    {
        var obstacles = new List<ClientMergeObstacle>();
        if (DifferentTaxCodes(ContactKeys.TaxCode(keepTaxCode), ContactKeys.TaxCode(removeTaxCode)))
        {
            obstacles.Add(ClientMergeObstacle.DifferentTaxCodes);
        }
        // The order names the customer by the code that goes, and is sent as it was written.
        if (await context.ErpOrderExports.AnyAsync(
            e => e.Quote.ClientId == removeId && e.Status != ErpExportStatuses.Sent, cancellationToken))
        {
            obstacles.Add(ClientMergeObstacle.OrderNotSent);
        }
        return obstacles;
    }

    private static string Explain(ClientMergeObstacle obstacle, Client remove) => obstacle switch
    {
        ClientMergeObstacle.DifferentTaxCodes =>
            "The two clients have different tax codes, so they are not the same customer. If one is wrong, correct it first.",
        ClientMergeObstacle.OrderNotSent =>
            $"An order of client '{remove.Code}' has not reached the ERP yet, and it names that code. Send it first, or keep '{remove.Code}' instead.",
        _ => throw new ArgumentOutOfRangeException(nameof(obstacle)),
    };

    private static bool DifferentTaxCodes(string? one, string? other) => one is not null && other is not null && one != other;

    private static void Take(IReadOnlyList<ClientField> fields, Client keep, Client remove)
    {
        foreach (var field in fields)
        {
            switch (field)
            {
                case ClientField.FullName: keep.FullName = remove.FullName; break;
                case ClientField.Address: keep.Address = remove.Address; break;
                case ClientField.City: keep.City = remove.City; break;
                case ClientField.Phone: keep.Phone = remove.Phone; break;
                case ClientField.Mobile: keep.Mobile = remove.Mobile; break;
                case ClientField.Email: keep.Email = remove.Email; break;
                case ClientField.TaxCode: keep.TaxCode = remove.TaxCode; break;
                case ClientField.ShippingAddress: keep.ShippingAddress = remove.ShippingAddress; break;
                case ClientField.ShippingCity: keep.ShippingCity = remove.ShippingCity; break;
                case ClientField.Source: keep.SourceId = remove.SourceId; break;
                case ClientField.ReferredBy when remove.ReferredByClientId != keep.Id: keep.ReferredByClientId = remove.ReferredByClientId; break;
                case ClientField.ReferredBy: break;
                default: throw new BusinessRuleException($"'{field}' is not a field of a client.");
            }
        }
    }

    private static void EnsureTwo(int first, int second)
    {
        if (first == second) throw new BusinessRuleException("These are the same client twice: choose two different ones.");
    }

    private static string? Cut(string? text) =>
        text is null || text.Length <= AuditEntry.UserMaxLength ? text : text[..AuditEntry.UserMaxLength];
}
