using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Clients entered twice: finding them, and making one of two. Never by itself: an Admin decides each time.</summary>
public interface IClientMergeService
{
    /// <summary>
    /// Pairs of clients who may be the same, the surest first. Left out: pairs with different tax codes, those said to be
    /// different people, and numbers or addresses shared by so many clients that they say nothing.
    /// </summary>
    Task<PagedResult<ClientDuplicateDto>> ListDuplicatesAsync(PageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Remembers that two clients are not the same, or forgets it.</summary>
    Task SetDistinctAsync(SetClientsDistinctRequest request, CancellationToken cancellationToken = default);

    /// <summary>What a merge would do: both clients, what each has, and what is in the way. Changes nothing.</summary>
    Task<ClientMergePreviewDto> PreviewAsync(int keepId, int removeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes one client of two: moves everything of the second to the first, keeps its code as a former one and removes it,
    /// all or nothing. The caller must work in every store. Refused when something is in the way, and with a
    /// <see cref="ConflictException"/> when either client changed since it was compared.
    /// </summary>
    Task<ClientDto> MergeAsync(int keepId, MergeClientsRequest request, CancellationToken cancellationToken = default);
}
