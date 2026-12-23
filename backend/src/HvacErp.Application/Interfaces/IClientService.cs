using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Client registry use cases.</summary>
public interface IClientService
{
    /// <summary>One page of clients, searched, filtered and sorted as <paramref name="request"/> asks (see <see cref="ClientListQuery"/>).</summary>
    Task<PagedResult<ClientDto>> ListAsync(ClientListQuery request, CancellationToken cancellationToken = default);
    /// <summary>Gets one client.</summary>
    Task<ClientDto> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>
    /// Clients who may be the one being entered: the same tax code, phone number or e-mail, however they were typed. The
    /// surest first, at most five. Nothing is decided here: the person entering the client does.
    /// </summary>
    Task<IReadOnlyList<ClientMatchDto>> FindMatchesAsync(ClientMatchRequest request, CancellationToken cancellationToken = default);
    /// <summary>Creates a client.</summary>
    Task<ClientDto> CreateAsync(UpsertClientRequest request, CancellationToken cancellationToken = default);
    /// <summary>Updates a client.</summary>
    Task<ClientDto> UpdateAsync(int id, UpsertClientRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Hard-deletes a client that has no quotes or repairs (refused otherwise, so business history is
    /// never wiped by accident). Clients it referred keep existing with the referral link cleared.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
