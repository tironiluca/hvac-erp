using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>The client page: one customer and everything the company has done for them.</summary>
public interface IClientOverviewService
{
    /// <summary>
    /// The client with their newest quotes, appointments, repairs, F-Gas records and documents, in the
    /// stores the caller is working in. Throws <c>NotFoundException</c> when the client does not exist.
    /// </summary>
    Task<ClientOverviewDto> GetAsync(int clientId, CancellationToken cancellationToken = default);
}
