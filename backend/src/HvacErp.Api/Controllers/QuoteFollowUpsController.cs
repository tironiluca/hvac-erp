using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// What there is to do about a quote (<c>/api/quotes/{quoteId}/follow-ups</c>). The quote itself lists
/// them (<c>followUps</c>); the dashboard has the caller's own that are due.
/// </summary>
[ApiController]
[Authorize]
[Route("api/quotes/{quoteId:int}/follow-ups")]
public class QuoteFollowUpsController(IQuoteFollowUpService followUps) : ControllerBase
{
    /// <summary>
    /// Who a follow-up of this quote can be given to: active members in Sales or Admin who work in the
    /// quote's store, by name.
    /// </summary>
    [HttpGet("owners")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<List<FollowUpOwnerDto>>> GetOwners(int quoteId, CancellationToken cancellationToken) =>
        Ok(await followUps.GetOwnersAsync(quoteId, cancellationToken));

    /// <summary>
    /// Adds a follow-up, for the caller unless <c>ownerId</c> names someone else. 400 without a due day,
    /// for a note over 2000 characters, or for an owner the quote's follow-ups cannot be given to.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteFollowUpDto>> Add(int quoteId, SaveFollowUpRequest request, CancellationToken cancellationToken) =>
        Ok(await followUps.AddAsync(quoteId, request, cancellationToken));

    /// <summary>Changes a follow-up's day, note or owner (kept when <c>ownerId</c> is omitted). The same 400s as adding one.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteFollowUpDto>> Update(int quoteId, int id, SaveFollowUpRequest request, CancellationToken cancellationToken) =>
        Ok(await followUps.UpdateAsync(quoteId, id, request, cancellationToken));

    /// <summary>Marks a follow-up done. One already done stays as it was.</summary>
    [HttpPost("{id:int}/done")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteFollowUpDto>> MarkDone(int quoteId, int id, CancellationToken cancellationToken) =>
        Ok(await followUps.SetDoneAsync(quoteId, id, done: true, cancellationToken));

    /// <summary>Puts a follow-up back among those to do.</summary>
    [HttpDelete("{id:int}/done")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteFollowUpDto>> Reopen(int quoteId, int id, CancellationToken cancellationToken) =>
        Ok(await followUps.SetDoneAsync(quoteId, id, done: false, cancellationToken));

    /// <summary>Removes a follow-up added by mistake.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Delete(int quoteId, int id, CancellationToken cancellationToken)
    {
        await followUps.DeleteAsync(quoteId, id, cancellationToken);
        return NoContent();
    }
}
