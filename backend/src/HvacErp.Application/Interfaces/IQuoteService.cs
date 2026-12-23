using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Quote use cases: CRUD plus the Draft → SurveyDone / Recalled → Confirmed lifecycle.</summary>
public interface IQuoteService
{
    /// <summary>One page of quotes, searched, filtered and sorted in the database (newest first by default).</summary>
    Task<PagedResult<QuoteListItemDto>> ListAsync(QuoteListQuery request, CancellationToken cancellationToken = default);
    /// <summary>Gets the full quote.</summary>
    Task<QuoteDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Creates, numbers and prices a quote.</summary>
    Task<QuoteDetailDto> CreateAsync(UpsertQuoteRequest request, CancellationToken cancellationToken = default);
    /// <summary>Replaces the quote's content and re-prices it; refused once confirmed.</summary>
    Task<QuoteDetailDto> UpdateAsync(int id, UpsertQuoteRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Copies the quote as its next revision (same number and version) at current prices: how a confirmed
    /// or outdated quote is reopened.
    /// </summary>
    Task<QuoteDetailDto> CreateRevisionAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Copies the quote as the next version under its number: an alternative for the same client, at current prices.</summary>
    Task<QuoteDetailDto> CreateVersionAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Copies the quote under a number of its own, for the same client or another one, at current prices.</summary>
    Task<QuoteDetailDto> DuplicateAsync(int id, DuplicateQuoteRequest request, CancellationToken cancellationToken = default);
    /// <summary>Every version and revision under the quote's number, the quote included, oldest first.</summary>
    Task<IReadOnlyList<QuoteListItemDto>> GetSeriesAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Appends a SurveyDone event.</summary>
    Task MarkSurveyDoneAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Appends a Recalled event with optional notes.</summary>
    Task RecallAsync(int id, RecallQuoteRequest request, CancellationToken cancellationToken = default);
    /// <summary>Marks the quote confirmed (terminal, locks editing). Sales/Admin only.</summary>
    Task ConfirmAsync(int id, string? rowVersion = null, CancellationToken cancellationToken = default);
    /// <summary>Flips the customer's acceptance of an incentive that requires it (allowed on confirmed quotes). Sales/Admin only.</summary>
    Task ToggleIncentiveConfirmationAsync(int id, int schemeId, CancellationToken cancellationToken = default);
    /// <summary>Deletes a quote and its children.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
