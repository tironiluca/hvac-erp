using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of repairs and revisions. <see cref="PageRequest.Search"/> matches the client's name or code, the
/// brand or the description, or the repair id when the term is a number; sortable by <c>insertedAt</c>
/// (default, newest first), <c>type</c>, <c>client</c>, <c>brand</c>, <c>status</c>, <c>total</c> and <c>store</c>.
/// </summary>
public class RepairListQuery : PageRequest
{
    /// <summary>Only this client's repairs.</summary>
    public int? ClientId { get; set; }

    /// <summary>Only repairs in this status (a <see cref="RepairStatusCodes"/> code).</summary>
    public string? Status { get; set; }

    /// <summary>Only repairs or only revisions.</summary>
    public RepairType? Type { get; set; }

    /// <summary>Only urgent repairs (true) or only the others (false).</summary>
    public bool? Urgent { get; set; }

    /// <summary>
    /// Only this store's records. It narrows what the caller already sees and never widens it: a store
    /// outside the caller's stores matches nothing.
    /// </summary>
    public int? StoreId { get; set; }

    /// <summary>Only those that need someone to step in, by the kind <c>LateVisits</c> of <c>GET /api/dashboard/attention</c>.</summary>
    public string? Attention { get; set; }

    /// <summary>With <see cref="Attention"/>: the caller's calendar day (a date-only value); today in UTC when left out.</summary>
    public DateTime? Today { get; set; }
}

/// <summary>A repair row in the list view, with the store it belongs to.</summary>
public record RepairListItemDto(
    int Id,
    RepairType Type,
    string Status,
    int ClientId,
    string ClientName,
    string? Brand,
    string Description,
    bool Urgent,
    DateTime InsertedAt,
    decimal Total,
    int StoreId,
    string StoreName);

/// <summary>A labour / consumable line on a repair.</summary>
public record RepairServiceItemDto(int Id, int ServiceItemId, string ServiceItemName, decimal Quantity, decimal UnitPrice);

/// <summary>An appointment on a repair.</summary>
/// <param name="Slot">The time band; null for some time that day.</param>
/// <param name="RowVersion">Sent back when its status is set; a mismatch is a 409.</param>
/// <param name="Status">How far it has come, as on the calendar; set with <c>PATCH /api/appointments/{id}/status</c>.</param>
/// <param name="StatusReason">Why it was not done.</param>
/// <param name="StatusAt">When it got its status; null while it is only planned.</param>
public record RepairScheduleEntryDto(
    int Id, int? InstallerId, string? InstallerName, DateTime Date, string? Notes, string? Slot, string RowVersion,
    string Status, string? StatusReason, DateTime? StatusAt);

/// <summary>One entry of a repair's status history.</summary>
public record RepairStatusEventDto(int Id, string Status, DateTime OccurredAt, string? Notes, string? ChangedBy);

/// <summary>The full repair with lines, appointments and status history.</summary>
/// <param name="HasPdf">Whether a work order has been generated; its short-lived link comes from its own endpoint.</param>
/// <param name="StoreId">The store it belongs to: which installers its visits may be given.</param>
/// <param name="RowVersion">Sent back when the repair is saved; a mismatch is a 409.</param>
public record RepairDetailDto(
    int Id,
    RepairType Type,
    string Status,
    int ClientId,
    string ClientName,
    int? QuoteId,
    string? Brand,
    string Description,
    bool Urgent,
    bool Predisposed,
    bool AllInclusive,
    int UnitCount,
    int SplitCount,
    decimal Rounding,
    DateTime InsertedAt,
    DateTime? InstallationDate,
    // Whether a work-order PDF has been generated; its link comes from GET /api/repairs/{id}/pdf-url.
    bool HasPdf,
    decimal Total,
    List<RepairServiceItemDto> ServiceItems,
    List<RepairScheduleEntryDto> ScheduleEntries,
    List<RepairStatusEventDto> StatusEvents,
    // Free-hand floor-plan sketch (vector JSON). Null when never drawn.
    JsonElement? FloorPlanSketch,
    int StoreId,
    string RowVersion);

/// <summary>A labour / consumable line sent when saving a repair.</summary>
public record RepairServiceItemInput(int ServiceItemId, decimal Quantity);

/// <summary>Create / update payload for a repair or revision.</summary>
/// <param name="RowVersion">For a change: the <c>RowVersion</c> the caller last saw; a mismatch is a 409. Not checked when omitted.</param>
public record UpsertRepairRequest(
    int ClientId,
    int? QuoteId,
    RepairType Type,
    string? Brand,
    string Description,
    bool Urgent,
    bool Predisposed,
    bool AllInclusive,
    int UnitCount,
    int SplitCount,
    decimal Rounding,
    DateTime? InstallationDate,
    List<RepairServiceItemInput> ServiceItems,
    JsonElement? FloorPlanSketch = null,
    string? RowVersion = null);

/// <summary>Moves a repair to a <c>repair_statuses</c> code.</summary>
public record ChangeRepairStatusRequest(string Status);

/// <summary>Moves several repairs to one <c>repair_statuses</c> code at once (a list's bulk action).</summary>
/// <param name="Ids">The repairs, 1 to <see cref="MaxIds"/> distinct ids.</param>
/// <param name="Status">The status code they move to.</param>
public record ChangeRepairStatusesRequest(IReadOnlyList<int> Ids, string Status)
{
    /// <summary>The most repairs one request may move.</summary>
    public const int MaxIds = 500;
}

/// <summary>What a bulk status change did.</summary>
/// <param name="Changed">Repairs moved to the status, each with a history event.</param>
/// <param name="Unchanged">Repairs that already had it, left as they were.</param>
public record BulkStatusChangeResult(int Changed, int Unchanged);

/// <summary>An appointment of a repair, as booked or changed.</summary>
/// <param name="AcceptConflicts">Goes ahead although the installer is on an installation at that time (409 otherwise).</param>
/// <param name="Slot">The time band, a code of <c>/api/lookups/day-slots</c>; null for some time that day.</param>
public record SaveRepairScheduleEntryRequest(int? InstallerId, DateTime Date, string? Notes, bool AcceptConflicts = false, string? Slot = null);

/// <summary>Public URL of a generated repair work order.</summary>
public record RepairPdfResponse(string Url);
