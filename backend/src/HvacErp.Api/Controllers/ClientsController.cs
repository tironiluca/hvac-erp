using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>Customer registry (<c>/api/clients</c>).</summary>
[ApiController]
[Authorize]
[Route("api/clients")]
public class ClientsController(IClientService clients, IClientDataService clientData, IClientOverviewService overviews, IClientMergeService merges) : ControllerBase
{
    /// <summary>
    /// One page of clients: <c>page</c> (from 1), <c>size</c> (1–100, default 25), <c>sort</c>
    /// (<c>fullName</c>, <c>code</c>, <c>city</c> or <c>source</c>, optionally <c>:asc</c> / <c>:desc</c>;
    /// default by name), <c>search</c> (name, code, phone or mobile, case-insensitive), and the filters
    /// <c>sourceId</c> and <c>city</c>. Returns the rows with the total matching across every page;
    /// 400 for an unknown sort field or a page / size out of range.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ClientDto>>> List([FromQuery] ClientListQuery query, CancellationToken cancellationToken) =>
        Ok(await clients.ListAsync(query, cancellationToken));

    /// <summary>Gets one client by id. 404 when missing.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClientDto>> GetById(int id, CancellationToken cancellationToken) =>
        Ok(await clients.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// The client page in one call: the registry entry and the newest quotes, appointments (installations
    /// and repair visits), repairs, F-Gas records and documents that name the client, each with how many
    /// there are in all. Only records of the stores the caller is working in. Documents carry no link:
    /// each opens through its record's own endpoint. 404 when the client is missing.
    /// </summary>
    [HttpGet("{id:int}/overview")]
    public async Task<ActionResult<ClientOverviewDto>> GetOverview(int id, CancellationToken cancellationToken) =>
        Ok(await overviews.GetAsync(id, cancellationToken));

    /// <summary>
    /// Everything held about one client, for a data-access request: the registry entry and every quote,
    /// ERP order, repair, installation and F-Gas record that names them (documents by name, no links).
    /// Recorded in the audit trail. Admin only; the caller must work across every store (400 otherwise).
    /// </summary>
    [HttpGet("{id:int}/export")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ClientDataExportDto>> Export(int id, CancellationToken cancellationToken) =>
        Ok(await clientData.ExportAsync(id, cancellationToken));

    /// <summary>
    /// Clients who may be the one being entered: the same tax code (<c>strong</c>), phone number or e-mail, whatever
    /// spaces or prefixes they were typed with; the surest first, at most five. Saves nothing. A POST, so that nobody's
    /// contact details end up in an address or a log.
    /// </summary>
    [HttpPost("matches")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<IReadOnlyList<ClientMatchDto>>> FindMatches(ClientMatchRequest request, CancellationToken cancellationToken) =>
        Ok(await clients.FindMatchesAsync(request, cancellationToken));

    /// <summary>
    /// Pairs of clients who may be the same, the surest first: the same tax code (<c>strong</c>), phone number or e-mail.
    /// Left out: pairs with different tax codes, those said to be different people, and a number or e-mail that more than
    /// five clients share. Paged by <c>page</c> and <c>size</c>. Admin only.
    /// </summary>
    [HttpGet("duplicates")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<PagedResult<ClientDuplicateDto>>> ListDuplicates([FromQuery] PageRequest query, CancellationToken cancellationToken) =>
        Ok(await merges.ListDuplicatesAsync(query, cancellationToken));

    /// <summary>Remembers that two clients are different people, so that they are no longer proposed as duplicates, or forgets it. Admin only.</summary>
    [HttpPut("duplicates/distinct")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetDistinct(SetClientsDistinctRequest request, CancellationToken cancellationToken)
    {
        await merges.SetDistinctAsync(request, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// What merging client <c>otherId</c> into this one would do: both clients, how much each has, and what is in the way.
    /// Changes nothing. Admin only; the caller must work across every store (400 otherwise).
    /// </summary>
    [HttpGet("{id:int}/merge/{otherId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ClientMergePreviewDto>> PreviewMerge(int id, int otherId, CancellationToken cancellationToken) =>
        Ok(await merges.PreviewAsync(id, otherId, cancellationToken));

    /// <summary>
    /// Merges another client into this one: its quotes, repairs and referrals move here, its code is kept as a former one,
    /// and it is removed, all or nothing. Recorded in the audit trail; it cannot be undone. 400 when something is in the way
    /// (see the preview), 409 when either client changed since it was compared. Admin only; the caller must work across every store.
    /// </summary>
    [HttpPost("{id:int}/merge")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClientDto>> Merge(int id, MergeClientsRequest request, CancellationToken cancellationToken) =>
        Ok(await merges.MergeAsync(id, request, cancellationToken));

    /// <summary>Creates a client. 409 when the client code is already taken.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<ClientDto>> Create(UpsertClientRequest request, CancellationToken cancellationToken)
    {
        var created = await clients.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Updates a client's registry data. 409 with <c>changed</c> when someone else edited it since the <c>RowVersion</c> sent.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<StaleRecordProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClientDto>> Update(int id, UpsertClientRequest request, CancellationToken cancellationToken) =>
        Ok(await clients.UpdateAsync(id, request, cancellationToken));

    /// <summary>Deletes a client with no quotes or repairs (400 otherwise). Admin only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await clients.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
