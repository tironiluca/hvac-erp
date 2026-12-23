using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of quotes. <see cref="PageRequest.Search"/> matches the client's name or code, or the quote
/// number when the term is a number; sortable by <c>createdAt</c> (default, newest first), <c>number</c>,
/// <c>client</c>, <c>department</c>, <c>status</c>, <c>finalPrice</c> and <c>store</c>.
/// </summary>
public class QuoteListQuery : PageRequest
{
    /// <summary>Only this client's quotes.</summary>
    public int? ClientId { get; set; }

    /// <summary>Only quotes in this status (a <see cref="QuoteStatusCodes"/> code).</summary>
    public string? Status { get; set; }

    /// <summary>Only quotes of this department (a <see cref="QuoteDepartmentCodes"/> code).</summary>
    public string? Department { get; set; }

    /// <summary>
    /// Only this store's records. It narrows what the caller already sees and never widens it: a store
    /// outside the caller's stores matches nothing.
    /// </summary>
    public int? StoreId { get; set; }

    /// <summary>Only quotes with a follow-up still to do, due on this day or before it (a date-only value).</summary>
    public DateTime? FollowUpBy { get; set; }

    /// <summary>With <see cref="FollowUpBy"/>: true counts only the caller's own follow-ups.</summary>
    public bool? FollowUpMine { get; set; }

    /// <summary>Only those that need someone to step in, by the kind (<c>IdleQuotes</c> or <c>OverdueFollowUps</c>) of <c>GET /api/dashboard/attention</c>.</summary>
    public string? Attention { get; set; }

    /// <summary>With <see cref="Attention"/>: the caller's calendar day (a date-only value); today in UTC when left out.</summary>
    public DateTime? Today { get; set; }
}

/// <summary>A quote row in the list view, with the store it belongs to.</summary>
public record QuoteListItemDto(
    int Id,
    int Number,
    int Version,
    int Revision,
    int ClientId,
    string ClientName,
    string ClientCode,
    string Department,
    DateTime CreatedAt,
    string CurrentStatus,
    decimal FinalPrice,
    int StoreId,
    string StoreName);

/// <summary>The full quote as shown in the wizard, including derived lifecycle flags.</summary>
/// <param name="SurveyDone">Derived from <c>StatusEvents</c>, like the other workflow flags and dates: the event log is authoritative.</param>
/// <param name="HasPdf">Whether a PDF has been generated; its short-lived link comes from its own endpoint.</param>
/// <param name="StoreId">The store it belongs to: which installers its records may be given.</param>
public record QuoteDetailDto(
    int Id,
    int Number,
    int Version,
    int Revision,
    int? ParentQuoteId,
    int ClientId,
    string ClientName,
    int? OperatorId,
    string? OperatorName,
    string Department,
    DateTime CreatedAt,
    string CurrentStatus,
    // Derived from StatusEvents for convenience — the event log is authoritative.
    bool SurveyDone,
    DateTime? SurveyDate,
    bool Recalled,
    DateTime? RecalledDate,
    string? RecallNotes,
    bool Confirmed,
    DateTime? ConfirmedDate,
    bool Predisposed,
    string Vat,
    decimal ManualDiscount,
    decimal MachinesPrice,
    decimal InstallationPrice,
    decimal Rounding,
    decimal FinalPrice,
    List<QuoteIncentiveDto> Incentives,
    string? InstallationAddress,
    string? InstallationCity,
    string? InstallationPositionNotes,
    string? FloorPlanImageUrl,
    // Whether a customer PDF has been generated; its link comes from GET /api/quotes/{id}/pdf-url.
    bool HasPdf,
    List<QuoteProductDto> Products,
    List<DuctedUnitDto> DuctedUnits,
    List<QuoteServiceItemDto> ServiceItems,
    List<QuoteExtraDto> Extras,
    List<QuoteStatusEventDto> StatusEvents,
    List<QuoteAttachmentDto> Attachments,
    // Free-hand floor-plan sketch (vector JSON). Null when never drawn.
    JsonElement? FloorPlanSketch,
    // Still to do first, by due day; then those done, newest first.
    List<QuoteFollowUpDto> FollowUps,
    int StoreId,
    // Sent back when the quote is saved or confirmed; a mismatch is a 409.
    string RowVersion);

/// <summary>Something to do about a quote by a day, or that was done.</summary>
/// <param name="DueDate">The day it is due (date-only).</param>
/// <param name="Note">What to do or say.</param>
/// <param name="OwnerId">Who does it; null once that person's profile is gone.</param>
/// <param name="OwnerName">Their name, or e-mail address.</param>
/// <param name="DoneAt">When it was done; null while it is still to do.</param>
/// <param name="DoneBy">Who marked it done.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="CreatedBy">Who added it.</param>
public record QuoteFollowUpDto(
    int Id,
    DateTime DueDate,
    string? Note,
    Guid? OwnerId,
    string? OwnerName,
    DateTime? DoneAt,
    string? DoneBy,
    DateTime CreatedAt,
    string? CreatedBy);

/// <summary>A follow-up to add or change.</summary>
/// <param name="DueDate">The day it is due (date-only).</param>
/// <param name="Note">What to do or say, up to 2000 characters.</param>
/// <param name="OwnerId">Who does it. Omitted: the caller for a new one, whoever it was for a change.</param>
public record SaveFollowUpRequest(DateTime DueDate, string? Note = null, Guid? OwnerId = null);

/// <summary>Someone a quote's follow-up can be given to.</summary>
public record FollowUpOwnerDto(Guid Id, string Name);

/// <summary>An external / internal unit line on a quote, with list and net price.</summary>
public record QuoteProductDto(
    int Id,
    int ProductId,
    string Brand,
    string Model,
    ProductRole Role,
    int Quantity,
    decimal Price,
    decimal DiscountedPrice);

/// <summary>
/// An incentive on a quote. For a <c>QuoteAmount</c> scheme, <see cref="Mode"/> / <see cref="Value"/>
/// are what staff chose (<c>Fixed</c> € or <c>Percent</c> of the equipment list total) and
/// <see cref="Amount"/> the result; for an invoice discount, <see cref="Amount"/> is the grossed-up
/// total and <see cref="CustomerAmount"/> what the customer pays.
/// </summary>
public record QuoteIncentiveDto(
    int IncentiveSchemeId,
    string Code,
    string Label,
    string Kind,
    string? Mode,
    decimal? Value,
    decimal? Amount,
    decimal? CustomerAmount,
    bool RequiresConfirmation,
    bool Confirmed);



/// <summary>A labour / consumable line on a quote.</summary>
public record QuoteServiceItemDto(
    int Id,
    int ServiceItemId,
    string ServiceItemName,
    decimal Quantity,
    decimal UnitPrice);

/// <summary>An extra-work line on a quote.</summary>
public record QuoteExtraDto(
    int Id,
    int ExtraTypeId,
    string ExtraTypeCode,
    string ExtraTypeLabel,
    bool QuantityBased,
    decimal Quantity,
    decimal UnitPrice);

/// <summary>One entry of a quote's lifecycle history.</summary>
public record QuoteStatusEventDto(
    int Id,
    string Status,
    DateTime OccurredAt,
    string? Notes,
    string? ChangedBy);

/// <summary>A file attached to a quote.</summary>
public record QuoteAttachmentDto(int Id, string FileName, DateTime UploadedAt);

/// <summary>One ducted indoor unit (type + vent count).</summary>
public record DuctedUnitOutletDto(int Id, int Position, string SystemType, int VentCount);

/// <summary>A quote's ducted-system configuration and its outlets.</summary>
public record DuctedUnitDto(
    int Id,
    int CloudQuantity,
    int PlenumQuantity,
    bool HasFlexibleHose,
    int FlexibleHoseQuantity,
    bool HasRigidHose,
    int RigidHoseQuantity,
    int RemoteQuantity,
    List<DuctedUnitOutletDto> Outlets);

/// <summary>Product a client is buying as part of a quote. Price fields are always computed server-side from the catalog — never trust client-supplied prices.</summary>
public record QuoteProductInput(int ProductId, ProductRole Role, int Quantity);

/// <summary>
/// An incentive sent when saving a quote. <see cref="Mode"/> (<c>Fixed</c> € or <c>Percent</c> of the
/// equipment list total) and <see cref="Value"/> apply to <c>QuoteAmount</c> schemes; omitted, they
/// take the scheme's default. Computed schemes ignore them.
/// </summary>
public record QuoteIncentiveInput(int IncentiveSchemeId, string? Mode = null, decimal? Value = null);

/// <summary>One ducted indoor unit sent when saving a quote.</summary>
public record DuctedUnitOutletInput(int Position, string SystemType, int VentCount);

/// <summary>Ducted-system configuration sent when saving a quote.</summary>
public record DuctedUnitInput(
    int CloudQuantity,
    int PlenumQuantity,
    bool HasFlexibleHose,
    int FlexibleHoseQuantity,
    bool HasRigidHose,
    int RigidHoseQuantity,
    int RemoteQuantity,
    List<DuctedUnitOutletInput> Outlets);

/// <summary>A labour / consumable line sent when saving a quote.</summary>
public record QuoteServiceItemInput(int ServiceItemId, decimal Quantity);

/// <summary>One extra-work line on a quote. Price is resolved server-side from the <see cref="Domain.Entities.ExtraType"/>.</summary>
public record QuoteExtraInput(int ExtraTypeId, decimal Quantity);

/// <summary>
/// Create / update payload for a quote. Prices are computed server-side, never taken from the client.
/// An update leaves the quote's client and <see cref="ParentQuoteId"/> as they were at creation.
/// </summary>
public record UpsertQuoteRequest(
    int ClientId,
    int? OperatorId,
    int? ParentQuoteId,
    string Department,
    bool Predisposed,
    string Vat,
    decimal ManualDiscount,
    string? InstallationAddress,
    string? InstallationCity,
    string? InstallationPositionNotes,
    List<QuoteProductInput> Products,
    List<DuctedUnitInput> DuctedUnits,
    List<QuoteServiceItemInput> ServiceItems,
    List<QuoteExtraInput> Extras,
    JsonElement? FloorPlanSketch = null,
    List<QuoteIncentiveInput>? Incentives = null,
    string? RowVersion = null);

/// <summary>Confirms a quote.</summary>
/// <param name="RowVersion">The <c>RowVersion</c> the caller last saw; a mismatch is a 409. Not checked when omitted.</param>
public record ConfirmQuoteRequest(string? RowVersion = null);

/// <summary>Who a duplicated quote is for: <see cref="ClientId"/>, or the same client when omitted.</summary>
public record DuplicateQuoteRequest(int? ClientId = null);

/// <summary>A quote recall.</summary>
/// <param name="Notes">What was said.</param>
/// <param name="FollowUpDate">The day to call again (date-only): adds a follow-up for the caller, with the same notes.</param>
public record RecallQuoteRequest(string? Notes, DateTime? FollowUpDate = null);

/// <summary>Public URL of a generated quote PDF.</summary>
public record QuotePdfResponse(string Url);

/// <summary>A link to a private document (PDF, photo). It expires after a few minutes: ask again rather than keep it.</summary>
public record DocumentUrlDto(string Url);
