using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of the client registry. <see cref="PageRequest.Search"/> matches name, code, phone or mobile
/// (case-insensitive, anywhere in the text); sortable by <c>fullName</c> (default), <c>code</c>,
/// <c>city</c> and <c>source</c>.
/// </summary>
public class ClientListQuery : PageRequest
{
    /// <summary>Only clients from this source (how they found the company).</summary>
    public int? SourceId { get; set; }

    /// <summary>Only clients in this city (whole name, case-insensitive).</summary>
    public string? City { get; set; }
}

/// <summary>A client as returned by the API.</summary>
public record ClientDto(
    int Id,
    string Code,
    string FullName,
    string? Address,
    string? City,
    string? Phone,
    string? Mobile,
    string? Email,
    string? TaxCode,
    string? ShippingAddress,
    string? ShippingCity,
    int? SourceId,
    string? SourceDescription,
    int? ReferredByClientId,
    string RowVersion);

/// <summary>Create / update payload for a client.</summary>
/// <param name="RowVersion">For a change: the <c>RowVersion</c> the caller last saw; a mismatch is a 409. Not checked when omitted.</param>
public record UpsertClientRequest(
    string Code,
    string FullName,
    string? Address,
    string? City,
    string? Phone,
    string? Mobile,
    string? Email,
    string? TaxCode,
    string? ShippingAddress,
    string? ShippingCity,
    int? SourceId,
    int? ReferredByClientId,
    string? RowVersion = null);

/// <summary>What is about to be saved for a client, to look for others it may already be.</summary>
/// <param name="ExceptId">The client being edited, which is no match for itself.</param>
public record ClientMatchRequest(string? TaxCode, string? Phone, string? Mobile, string? Email, int? ExceptId = null);

/// <summary>What two clients have in common.</summary>
public enum ClientMatchField
{
    /// <summary>The tax code or VAT number: almost certainly the same customer.</summary>
    TaxCode,

    /// <summary>A phone or mobile number, which a family or an office may share.</summary>
    Phone,

    /// <summary>The e-mail address, which may be shared too.</summary>
    Email,
}

/// <summary>A client who may be the one being entered.</summary>
/// <param name="Same">What they have in common.</param>
/// <param name="Strong">Whether it is almost certainly the same customer (the same tax code).</param>
public record ClientMatchDto(int Id, string Code, string FullName, string? City, IReadOnlyList<ClientMatchField> Same, bool Strong);

/// <summary>Two clients who may be the same.</summary>
/// <param name="First">The one entered first.</param>
/// <param name="Second">The one entered later.</param>
/// <param name="Same">What they have in common.</param>
/// <param name="Strong">Whether they are almost certainly the same customer (the same tax code).</param>
public record ClientDuplicateDto(ClientDto First, ClientDto Second, IReadOnlyList<ClientMatchField> Same, bool Strong);

/// <summary>Says whether two clients are different people, so that they are no longer proposed as duplicates.</summary>
/// <param name="FirstId">One of them; the order does not matter.</param>
/// <param name="SecondId">The other.</param>
/// <param name="Distinct">False takes it back.</param>
public record SetClientsDistinctRequest(int FirstId, int SecondId, bool Distinct);

/// <summary>What stops two clients from becoming one.</summary>
public enum ClientMergeObstacle
{
    /// <summary>They have different tax codes, so they are different customers, or one was typed wrong.</summary>
    DifferentTaxCodes,

    /// <summary>An order that names the client who goes has not reached the ERP yet.</summary>
    OrderNotSent,
}

/// <summary>One of the two clients of a merge.</summary>
/// <param name="Client">The registry entry, with the version to send back.</param>
/// <param name="ReferredByName">The name of the client who referred them, if any.</param>
/// <param name="Quotes">How many quotes they have, in every store.</param>
/// <param name="Repairs">How many repairs they have, in every store.</param>
/// <param name="Referred">How many clients they referred.</param>
public record ClientMergeSideDto(ClientDto Client, string? ReferredByName, int Quotes, int Repairs, int Referred);

/// <summary>What a merge would do.</summary>
/// <param name="Keep">The client that stays.</param>
/// <param name="Remove">The one whose quotes, repairs and referrals move to the first, and that is then removed.</param>
/// <param name="Obstacles">What is in the way; empty when they can be merged. Keeping the other one may have fewer.</param>
public record ClientMergePreviewDto(ClientMergeSideDto Keep, ClientMergeSideDto Remove, IReadOnlyList<ClientMergeObstacle> Obstacles);

/// <summary>A field of a client that a merge can take from either of the two.</summary>
public enum ClientField
{
    FullName,
    Address,
    City,
    Phone,
    Mobile,
    Email,
    TaxCode,
    ShippingAddress,
    ShippingCity,
    Source,
    ReferredBy,
}

/// <summary>Merges a client into the one the address names.</summary>
/// <param name="RemoveId">The client that goes.</param>
/// <param name="KeepVersion">The <c>RowVersion</c> of the one that stays, as it was compared.</param>
/// <param name="RemoveVersion">The <c>RowVersion</c> of the one that goes, as it was compared.</param>
/// <param name="Take">The fields whose value comes from the one that goes; every other keeps the value it has, empty or not.</param>
public record MergeClientsRequest(
    int RemoveId,
    string KeepVersion,
    string RemoveVersion,
    IReadOnlyList<ClientField>? Take = null);

/// <summary>
/// Everything held about one client, for a data-access request: their registry entry and every quote,
/// order sent to the ERP, repair, installation and F-Gas record that names them. Documents are listed
/// by name (each opens from its record); no link is included.
/// </summary>
/// <param name="ExportedAt">When the export was made (UTC).</param>
/// <param name="ExportedBy">Who made it.</param>
/// <param name="Client">The registry entry.</param>
/// <param name="ReferredByClientCode">The code of the client who referred them, if any.</param>
/// <param name="Quotes">Every quote, with its lines, status history and attachments.</param>
/// <param name="ErpOrders">Every order sent to the ERP for those quotes, with the payload as sent.</param>
/// <param name="Repairs">Every repair and revision, with lines, visits and status history.</param>
/// <param name="Installations">Every scheduled installation of those quotes.</param>
/// <param name="FGasRecords">Every F-Gas record of those quotes and repairs.</param>
public record ClientDataExportDto(
    DateTime ExportedAt,
    string? ExportedBy,
    ClientDto Client,
    string? ReferredByClientCode,
    IReadOnlyList<string> FormerCodes,
    IReadOnlyList<QuoteDetailDto> Quotes,
    IReadOnlyList<ClientErpOrderDto> ErpOrders,
    IReadOnlyList<RepairDetailDto> Repairs,
    IReadOnlyList<ScheduledInstallationDto> Installations,
    IReadOnlyList<FGasRecordDto> FGasRecords);

/// <summary>An order sent to the ERP for one of the client's quotes.</summary>
/// <param name="QuoteId">The quote it was made from.</param>
/// <param name="Status">Delivery status of the outbox row.</param>
/// <param name="ErpOrderNumber">The ERP's order number, once known.</param>
/// <param name="InvoiceNumber">The ERP's invoice number, once known.</param>
/// <param name="CreatedAt">When the order was queued.</param>
/// <param name="SentAt">When the ERP accepted it.</param>
/// <param name="Payload">The order exactly as sent (frozen at confirmation).</param>
public record ClientErpOrderDto(
    int QuoteId,
    string Status,
    string? ErpOrderNumber,
    string? InvoiceNumber,
    DateTime CreatedAt,
    DateTime? SentAt,
    System.Text.Json.JsonElement Payload);

/// <summary>
/// The client page: the registry entry and, of every kind of record that names the client, the newest
/// ones. Only the records of the stores the caller is working in, as in the lists.
/// </summary>
/// <param name="Client">The registry entry.</param>
/// <param name="ReferredByClientName">The name of the client who referred them, if any.</param>
/// <param name="FormerCodes">The codes of clients merged into this one.</param>
/// <param name="Quotes">Their quotes, newest first.</param>
/// <param name="Appointments">Installations and repair visits together, latest date first (so the coming ones lead).</param>
/// <param name="Repairs">Their repairs and revisions, newest first.</param>
/// <param name="FGasRecords">The F-Gas records of those quotes and repairs, newest first; null while the F-Gas module is off.</param>
/// <param name="Documents">Generated PDFs and uploaded photos, by name and without links: each opens through its record's own endpoint.</param>
public record ClientOverviewDto(
    ClientDto Client,
    string? ReferredByClientName,
    IReadOnlyList<string> FormerCodes,
    ClientRecordsDto<QuoteListItemDto> Quotes,
    ClientRecordsDto<ClientAppointmentDto> Appointments,
    ClientRecordsDto<RepairListItemDto> Repairs,
    ClientRecordsDto<ClientFGasRecordDto>? FGasRecords,
    ClientRecordsDto<ClientDocumentDto> Documents);

/// <summary>One kind of record on the client page.</summary>
/// <param name="Items">The newest ones, up to a fixed number.</param>
/// <param name="Total">How many there are in all.</param>
public record ClientRecordsDto<T>(IReadOnlyList<T> Items, int Total);

/// <summary>What an appointment on the client page is.</summary>
public enum ClientAppointmentKind
{
    /// <summary>The installation of a confirmed quote.</summary>
    Installation,

    /// <summary>A visit planned on a repair.</summary>
    RepairVisit,
}

/// <summary>A day somebody goes, or went, to the client.</summary>
/// <param name="Kind">Which record it is on.</param>
/// <param name="RecordId">The installation's id, or the repair's.</param>
/// <param name="Reference">The quote's number (<c>12/1</c>) or the repair's (<c>#45</c>).</param>
/// <param name="Date">The calendar day.</param>
/// <param name="Slot">The part of the day; null for a repair visit some time that day.</param>
/// <param name="Installers">Who goes.</param>
/// <param name="Notes">The appointment's own notes.</param>
/// <param name="HalfDays">How long it lasts, in half-days from the start of <c>Slot</c>, when it goes on past that time band.</param>
/// <param name="Status">How far it has come, as on the calendar.</param>
/// <param name="StatusReason">Why it was not done.</param>
public record ClientAppointmentDto(
    ClientAppointmentKind Kind,
    int RecordId,
    string Reference,
    DateTime Date,
    string? Slot,
    IReadOnlyList<string> Installers,
    string? Notes,
    int? HalfDays,
    string Status,
    string? StatusReason);

/// <summary>An F-Gas record with the quote or repair it is on.</summary>
/// <param name="Reference">The quote's number (<c>12/1</c>) or the repair's (<c>#45</c>).</param>
/// <param name="GasType">The refrigerant's code; the text as typed on records older than the refrigerants' list.</param>
/// <param name="Type">What was done, a code of <c>/api/lookups/fgas-record-types</c>.</param>
/// <param name="KilogramsOfGas">Kilograms put in or taken out; zero when none moved.</param>
/// <param name="Co2EquivalentTonnes">Their tonnes of CO₂ equivalent on the day of the record; null when the gas is unknown.</param>
/// <param name="LeakFound">What a leak check found; null for the other types.</param>
/// <param name="Void">The entry that voids it; null while it counts.</param>
public record ClientFGasRecordDto(
    int Id,
    int? QuoteId,
    int? RepairId,
    string Reference,
    string GasType,
    string Type,
    decimal KilogramsOfGas,
    decimal? Co2EquivalentTonnes,
    bool? LeakFound,
    bool HasExtraCharge,
    DateTime RecordedAt,
    FGasVoidDto? Void);

/// <summary>What a document on the client page is, which says the endpoint its link comes from.</summary>
public enum ClientDocumentKind
{
    /// <summary>A quote's generated PDF.</summary>
    QuotePdf,

    /// <summary>A photo or file uploaded on a quote.</summary>
    QuoteAttachment,

    /// <summary>An installation's generated work order.</summary>
    InstallationPdf,

    /// <summary>A repair's generated work order.</summary>
    RepairPdf,
}

/// <summary>A document of the client; its short-lived link comes from its record's own endpoint.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="RecordId">The quote's, installation's or repair's id.</param>
/// <param name="AttachmentId">The attachment's id, for an uploaded file.</param>
/// <param name="Reference">The quote's number (<c>12/1</c>) or the repair's (<c>#45</c>).</param>
/// <param name="FileName">The name it was uploaded with, for an uploaded file.</param>
/// <param name="Date">When the file was uploaded, or the date of the record a PDF was made from.</param>
public record ClientDocumentDto(
    ClientDocumentKind Kind,
    int RecordId,
    int? AttachmentId,
    string Reference,
    string? FileName,
    DateTime Date);
