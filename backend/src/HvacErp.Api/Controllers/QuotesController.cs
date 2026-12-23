using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using HvacErp.Api.Authorization;
using HvacErp.Api.Modules;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Erp;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Modules;
using HvacErp.Domain.Enums;

namespace HvacErp.Api.Controllers;

/// <summary>HVAC installation quotes (<c>/api/quotes</c>): CRUD, lifecycle transitions, PDF generation and photo attachments.</summary>
[ApiController]
[Authorize]
[Route("api/quotes")]
public class QuotesController(
    IQuoteService quotes,
    IQuotePdfService pdf,
    IQuoteAttachmentService attachments,
    IErpExportService erp,
    IInstallationTimesService installationTimes) : ControllerBase
{
    /// <summary>
    /// One page of quotes: <c>page</c> (from 1), <c>size</c> (1–100, default 25), <c>sort</c>
    /// (<c>createdAt</c>, <c>number</c>, <c>client</c>, <c>department</c>, <c>status</c>,
    /// <c>finalPrice</c> or <c>store</c>, optionally <c>:asc</c> / <c>:desc</c>; default newest first),
    /// <c>search</c> (client name or code, case-insensitive, or the quote number), and the filters
    /// <c>clientId</c>, <c>status</c>, <c>department</c>, <c>storeId</c> (within the caller's stores) and
    /// <c>followUpBy</c> (a follow-up still to do by that day; the caller's own with <c>followUpMine</c>).
    /// Returns the rows with the total matching across every page; 400 for a page or size out of range
    /// or a sort the list does not offer.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<QuoteListItemDto>>> List([FromQuery] QuoteListQuery query, CancellationToken cancellationToken) =>
        Ok(await quotes.ListAsync(query, cancellationToken));

    /// <summary>Gets the full quote: lines, ducted units, extras, status history and attachments.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<QuoteDetailDto>> GetById(int id, CancellationToken cancellationToken) =>
        Ok(await quotes.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// How long the quote takes a crew to install: its units, air outlets and extras, each times the company's
    /// hours for one. Both figures are null when the company has not entered its hours or nothing is to install.
    /// </summary>
    [HttpGet("{id:int}/installation-estimate")]
    public async Task<ActionResult<InstallationEstimateDto>> GetInstallationEstimate(int id, CancellationToken cancellationToken) =>
        Ok(await installationTimes.EstimateAsync(id, cancellationToken));

    /// <summary>Creates a quote: assigns Number/Version/Revision and prices it server-side. 400 on incompatible units.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteDetailDto>> Create(UpsertQuoteRequest request, CancellationToken cancellationToken)
    {
        return Created(await quotes.CreateAsync(request, cancellationToken));
    }

    /// <summary>
    /// Every version and revision under the quote's number (the quote included), ordered by version then
    /// revision, as list rows.
    /// </summary>
    [HttpGet("{id:int}/series")]
    public async Task<ActionResult<IReadOnlyList<QuoteListItemDto>>> GetSeries(int id, CancellationToken cancellationToken) =>
        Ok(await quotes.GetSeriesAsync(id, cancellationToken));

    /// <summary>
    /// Copies the quote, whatever its status, as its next revision: a new draft with the same number and
    /// version, in the same store, at current prices. The status history, customer acceptances, PDF and
    /// attachments stay with the original.
    /// </summary>
    [HttpPost("{id:int}/revisions")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteDetailDto>> CreateRevision(int id, CancellationToken cancellationToken) =>
        Created(await quotes.CreateRevisionAsync(id, cancellationToken));

    /// <summary>
    /// Copies the quote as the next version under its number: a new draft that offers the same client an
    /// alternative. The same content is copied as for a revision.
    /// </summary>
    [HttpPost("{id:int}/versions")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteDetailDto>> CreateVersion(int id, CancellationToken cancellationToken) =>
        Created(await quotes.CreateVersionAsync(id, cancellationToken));

    /// <summary>
    /// Copies the quote as a new draft with a number of its own, for the same client or the one in
    /// <c>clientId</c>. The installation site (address, position notes, floor plan) is copied only for
    /// the same client. 404 for an unknown client.
    /// </summary>
    [HttpPost("{id:int}/duplicates")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuoteDetailDto>> Duplicate(int id, DuplicateQuoteRequest request, CancellationToken cancellationToken) =>
        Created(await quotes.DuplicateAsync(id, request, cancellationToken));

    private CreatedAtActionResult Created(QuoteDetailDto quote) => CreatedAtAction(nameof(GetById), new { id = quote.Id }, quote);

    /// <summary>
    /// Replaces the quote's content and re-prices it. 400 once the quote is confirmed.
    /// 409 with <c>changed</c> when someone else edited it since the <c>RowVersion</c> sent.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<QuoteDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<StaleRecordProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<QuoteDetailDto>> Update(int id, UpsertQuoteRequest request, CancellationToken cancellationToken) =>
        Ok(await quotes.UpdateAsync(id, request, cancellationToken));

    /// <summary>Records that the site survey happened.</summary>
    [HttpPost("{id:int}/survey")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> MarkSurveyDone(int id, CancellationToken cancellationToken)
    {
        await quotes.MarkSurveyDoneAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Records a customer recall, with optional notes and, in <c>followUpDate</c>, the day to call again:
    /// it becomes a follow-up of the caller's.
    /// </summary>
    [HttpPost("{id:int}/recall")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Recall(int id, RecallQuoteRequest request, CancellationToken cancellationToken)
    {
        await quotes.RecallAsync(id, request, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Marks the quote confirmed (terminal; the quote becomes read-only). Sales/Admin only.
    /// 409 with <c>changed</c> when someone else edited it since the <c>RowVersion</c> sent.
    /// </summary>
    [HttpPost("{id:int}/confirm")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<StaleRecordProblem>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirm(
        int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ConfirmQuoteRequest? request, CancellationToken cancellationToken)
    {
        await quotes.ConfirmAsync(id, request?.RowVersion, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// The quote's export to the main ERP (status, order number, last error); 204 when it has none
    /// (not confirmed yet, or confirmed before the integration was switched on).
    /// </summary>
    [HttpGet("{id:int}/erp-export")]
    [RequiresModule(AppModules.Erp)]
    public async Task<ActionResult<ErpExportDto>> GetErpExport(int id, CancellationToken cancellationToken) =>
        await erp.GetAsync(id, cancellationToken) is { } export ? Ok(export) : NoContent();

    /// <summary>
    /// Sends a confirmed quote to the main ERP now (creating the export if needed, retrying a failed
    /// one) and returns the outcome. 400 when no ERP is configured or the quote is not confirmed.
    /// </summary>
    [HttpPost("{id:int}/erp-export")]
    [RequiresModule(AppModules.Erp)]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<ErpExportDto>> SendToErp(int id, CancellationToken cancellationToken) =>
        Ok(await erp.SendNowAsync(id, cancellationToken));

    /// <summary>
    /// Asks the ERP where the quote's order stands now (state, invoice number; the worker also does
    /// it on a schedule) and returns the export. 400 when the order is not in the ERP or the ERP does
    /// not answer, 409 while the export is being sent or read.
    /// </summary>
    [HttpPost("{id:int}/erp-export/status")]
    [RequiresModule(AppModules.Erp)]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<ErpExportDto>> RefreshErpStatus(int id, CancellationToken cancellationToken) =>
        Ok(await erp.RefreshStatusAsync(id, cancellationToken));

    /// <summary>
    /// Flips the customer's acceptance of an incentive that needs it (e.g. an invoice discount);
    /// allowed even on a confirmed quote. 404 when the quote does not carry the scheme, 400 when the
    /// scheme needs no confirmation.
    /// </summary>
    [HttpPost("{id:int}/incentives/{schemeId:int}/confirmation")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> ToggleIncentiveConfirmation(int id, int schemeId, CancellationToken cancellationToken)
    {
        await quotes.ToggleIncentiveConfirmationAsync(id, schemeId, cancellationToken);
        return NoContent();
    }

    /// <summary>Deletes a quote and its child rows. 400 while it has a scheduled installation, once it has F-Gas records or its order is already in the ERP.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await quotes.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Renders the customer quote PDF with the active template and stores it; returns a link to it that works for a few minutes.</summary>
    [HttpPost("{id:int}/pdf")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<QuotePdfResponse>> GeneratePdf(int id, CancellationToken cancellationToken)
    {
        var url = await pdf.GenerateAndStoreAsync(id, cancellationToken);
        return Ok(new QuotePdfResponse(url));
    }

    /// <summary>A link to the quote's generated PDF that works for a few minutes. 404 when none has been generated.</summary>
    [HttpGet("{id:int}/pdf-url")]
    public async Task<ActionResult<DocumentUrlDto>> GetPdfUrl(int id, CancellationToken cancellationToken) =>
        Ok(new DocumentUrlDto(await pdf.GetUrlAsync(id, cancellationToken)));

    /// <summary>A link to an attachment's file that works for a few minutes.</summary>
    [HttpGet("{id:int}/attachments/{attachmentId:int}/url")]
    public async Task<ActionResult<DocumentUrlDto>> GetAttachmentUrl(int id, int attachmentId, CancellationToken cancellationToken) =>
        Ok(new DocumentUrlDto(await attachments.GetUrlAsync(id, attachmentId, cancellationToken)));

    /// <summary>Uploads a photo or PDF to the quote (20 MB max). The type is read from the file's bytes; anything else is a 400.</summary>
    [HttpPost("{id:int}/attachments")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [RequestSizeLimit(20_000_000)]
    public async Task<ActionResult<QuoteAttachmentDto>> UploadAttachment(int id, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        var attachment = await attachments.UploadAsync(id, file.FileName, stream, file.ContentType, cancellationToken);
        return Ok(attachment);
    }

    /// <summary>Removes an attachment from the quote and from storage.</summary>
    [HttpDelete("{id:int}/attachments/{attachmentId:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> DeleteAttachment(int id, int attachmentId, CancellationToken cancellationToken)
    {
        await attachments.DeleteAsync(id, attachmentId, cancellationToken);
        return NoContent();
    }
}
