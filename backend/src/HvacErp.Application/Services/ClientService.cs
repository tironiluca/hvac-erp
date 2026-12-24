using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IClientService"/> over EF Core.</summary>
public class ClientService(IAppDbContext context, ICurrentUser currentUser) : IClientService
{
    private static readonly ListSort<Client> Sort = new ListSort<Client>(c => c.Id, "fullName")
        .Add("fullName", c => c.FullName)
        .Add("code", c => c.Code)
        .AddOptional("city", c => c.City)
        .AddOptional("source", c => c.Source == null ? null : c.Source.Description);

    public async Task<PagedResult<ClientDto>> ListAsync(ClientListQuery request, CancellationToken cancellationToken = default)
    {
        var query = context.Clients.AsQueryable();

        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var merged = await context.ClientsFormerlyAsync(term, cancellationToken);
            query = query.Where(c =>
                c.FullName.ToLower().Contains(term) ||
                c.Code.ToLower().Contains(term) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                (c.Mobile != null && c.Mobile.ToLower().Contains(term)) ||
                merged.Contains(c.Id));
        }

        if (request.SourceId is { } sourceId)
        {
            query = query.Where(c => c.SourceId == sourceId);
        }

        if (!string.IsNullOrWhiteSpace(request.City))
        {
            var city = request.City.Trim().ToLower();
            query = query.Where(c => c.City != null && c.City.ToLower() == city);
        }

        return await query.ToPageAsync(request, Sort, ToDto, cancellationToken);
    }

    public async Task<ClientDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.Clients.Where(c => c.Id == id).Select(ToDto).FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Client), id);
    }

    public async Task<IReadOnlyList<ClientMatchDto>> FindMatchesAsync(ClientMatchRequest request, CancellationToken cancellationToken = default)
    {
        var taxCode = ContactKeys.TaxCode(request.TaxCode);
        var phones = new[] { ContactKeys.Phone(request.Phone), ContactKeys.Phone(request.Mobile) }.OfType<string>().Distinct().ToArray();
        var (phone, other) = (phones.ElementAtOrDefault(0), phones.ElementAtOrDefault(1) ?? phones.ElementAtOrDefault(0));
        var email = ContactKeys.Email(request.Email);
        if (taxCode is null && phone is null && email is null) return [];

        // The database narrows the clients down on the bare letters and digits; what they really share is worked out below.
        var candidates = await context.Clients
            .Where(c => c.Id != request.ExceptId)
            .Where(c => request.ExceptId == null || !context.ClientDistinctions.Any(d =>
                (d.FirstClientId == request.ExceptId && d.SecondClientId == c.Id) || (d.SecondClientId == request.ExceptId && d.FirstClientId == c.Id)))
            .Select(c => new
            {
                Client = c,
                Tax = c.TaxCode!.Replace(" ", "").Replace(".", "").Replace("-", "").Replace("/", "").ToUpper(),
                Phone = c.Phone!.Replace(" ", "").Replace(".", "").Replace("-", "").Replace("/", "").Replace("(", "").Replace(")", ""),
                Mobile = c.Mobile!.Replace(" ", "").Replace(".", "").Replace("-", "").Replace("/", "").Replace("(", "").Replace(")", ""),
            })
            .Where(c =>
                (taxCode != null && c.Client.TaxCode != null && c.Tax.EndsWith(taxCode)) ||
                (phone != null && c.Client.Phone != null && (c.Phone.EndsWith(phone) || c.Phone.EndsWith(other!))) ||
                (phone != null && c.Client.Mobile != null && (c.Mobile.EndsWith(phone) || c.Mobile.EndsWith(other!))) ||
                (email != null && c.Client.Email != null && c.Client.Email.ToLower() == email))
            .OrderByDescending(c => taxCode != null && c.Client.TaxCode != null && c.Tax.EndsWith(taxCode))
            .ThenBy(c => c.Client.Id)
            .Take(20)
            .Select(c => new { c.Client.Id, c.Client.Code, c.Client.FullName, c.Client.City, c.Client.TaxCode, c.Client.Phone, c.Client.Mobile, c.Client.Email })
            .ToListAsync(cancellationToken);

        return candidates
            .Select(c =>
            {
                var same = new List<ClientMatchField>();
                if (taxCode is not null && ContactKeys.TaxCode(c.TaxCode) == taxCode) same.Add(ClientMatchField.TaxCode);
                if (phones.Contains(ContactKeys.Phone(c.Phone)) || phones.Contains(ContactKeys.Phone(c.Mobile))) same.Add(ClientMatchField.Phone);
                if (email is not null && ContactKeys.Email(c.Email) == email) same.Add(ClientMatchField.Email);
                return new ClientMatchDto(c.Id, c.Code, c.FullName, c.City, same, same.Contains(ClientMatchField.TaxCode));
            })
            .Where(m => m.Same.Count > 0)
            .OrderByDescending(m => m.Strong).ThenByDescending(m => m.Same.Count).ThenBy(m => m.Id)
            .Take(5)
            .ToList();
    }

    public async Task<ClientDto> CreateAsync(UpsertClientRequest request, CancellationToken cancellationToken = default)
    {
        var client = new Client();
        await context.EnsureOfferedClientSourceAsync(request.SourceId, null, cancellationToken);
        await EnsureNotFormerAsync(request.Code, cancellationToken);
        Apply(client, request);
        context.Clients.Add(client);
        await context.SaveChangesAsync(cancellationToken);
        return await GetByIdAsync(client.Id, cancellationToken);
    }

    public async Task<ClientDto> UpdateAsync(int id, UpsertClientRequest request, CancellationToken cancellationToken = default)
    {
        var client = await context.Clients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Client), id);
        client.EnsureUnchangedSince(request.RowVersion);
        await context.EnsureOfferedClientSourceAsync(request.SourceId, client.SourceId, cancellationToken);
        if (request.Code != client.Code) await EnsureNotFormerAsync(request.Code, cancellationToken);
        Apply(client, request);
        await context.SaveEditAsync(client, id, context.Clients.Where(c => c.Id == id), currentUser.Name, cancellationToken);
        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await context.Clients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Client), id);

        var quotes = await context.Quotes.CountAsync(q => q.ClientId == id, cancellationToken);
        var repairs = await context.Repairs.CountAsync(r => r.ClientId == id, cancellationToken);
        if (quotes > 0 || repairs > 0)
        {
            throw new BusinessRuleException(
                $"Client '{client.Code}' still has {quotes} quote(s) and {repairs} repair(s) — delete those first.");
        }

        var referred = await context.Clients.Where(c => c.ReferredByClientId == id).ToListAsync(cancellationToken);
        foreach (var other in referred)
        {
            other.ReferredByClientId = null;
            other.Touch(currentUser.Name);
        }

        context.Clients.Remove(client);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A code of a merged client still leads to the one it became, in searches and imports: nobody else may have it.</summary>
    private async Task EnsureNotFormerAsync(string code, CancellationToken cancellationToken)
    {
        var became = await context.ClientFormerCodes
            .Where(c => c.Code.ToLower() == code.ToLower())
            .Select(c => c.Client.Code + " " + c.Client.FullName)
            .FirstOrDefaultAsync(cancellationToken);
        if (became is not null)
        {
            throw new ConflictException($"The code '{code}' belonged to a client who was merged into '{became}'. Choose another.");
        }
    }

    private static void Apply(Client client, UpsertClientRequest request)
    {
        client.Code = request.Code;
        client.FullName = request.FullName;
        client.Address = request.Address;
        client.City = request.City;
        client.Phone = request.Phone;
        client.Mobile = request.Mobile;
        client.Email = request.Email;
        client.TaxCode = request.TaxCode;
        client.ShippingAddress = request.ShippingAddress;
        client.ShippingCity = request.ShippingCity;
        client.SourceId = request.SourceId;
        client.ReferredByClientId = request.ReferredByClientId;
    }

    /// <summary>The DTO as a projection, so a read selects only the columns it returns.</summary>
    internal static readonly System.Linq.Expressions.Expression<Func<Client, ClientDto>> ToDto = c => new ClientDto(
        c.Id, c.Code, c.FullName, c.Address, c.City, c.Phone, c.Mobile, c.Email, c.TaxCode,
        c.ShippingAddress, c.ShippingCity, c.SourceId, c.Source == null ? null : c.Source.Description, c.ReferredByClientId,
        c.ConcurrencyToken.ToString());
}
