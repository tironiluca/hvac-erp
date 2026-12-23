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
            query = query.Where(c =>
                c.FullName.ToLower().Contains(term) ||
                c.Code.ToLower().Contains(term) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                (c.Mobile != null && c.Mobile.ToLower().Contains(term)));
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

    public async Task<ClientDto> CreateAsync(UpsertClientRequest request, CancellationToken cancellationToken = default)
    {
        var client = new Client();
        await context.EnsureOfferedClientSourceAsync(request.SourceId, null, cancellationToken);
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
    private static readonly System.Linq.Expressions.Expression<Func<Client, ClientDto>> ToDto = c => new ClientDto(
        c.Id, c.Code, c.FullName, c.Address, c.City, c.Phone, c.Mobile, c.Email, c.TaxCode,
        c.ShippingAddress, c.ShippingCity, c.SourceId, c.Source == null ? null : c.Source.Description, c.ReferredByClientId,
        c.ConcurrencyToken.ToString());
}
