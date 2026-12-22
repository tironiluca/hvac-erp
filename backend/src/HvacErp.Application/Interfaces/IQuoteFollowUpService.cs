using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>What there is to do about a quote, by when and by whom. Works on a confirmed quote too.</summary>
public interface IQuoteFollowUpService
{
    /// <summary>
    /// Who a follow-up of the quote can be given to: active members with the Sales or Admin role who
    /// work in the quote's store, by name.
    /// </summary>
    Task<List<FollowUpOwnerDto>> GetOwnersAsync(int quoteId, CancellationToken cancellationToken = default);

    /// <summary>Adds a follow-up to the quote.</summary>
    Task<QuoteFollowUpDto> AddAsync(int quoteId, SaveFollowUpRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes a follow-up's day, note or owner.</summary>
    Task<QuoteFollowUpDto> UpdateAsync(int quoteId, int id, SaveFollowUpRequest request, CancellationToken cancellationToken = default);

    /// <summary>Marks a follow-up done, or to do again. Doing it twice keeps who did it first.</summary>
    Task<QuoteFollowUpDto> SetDoneAsync(int quoteId, int id, bool done, CancellationToken cancellationToken = default);

    /// <summary>Removes a follow-up added by mistake.</summary>
    Task DeleteAsync(int quoteId, int id, CancellationToken cancellationToken = default);
}
