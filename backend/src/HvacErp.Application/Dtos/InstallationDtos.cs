using System.Text.Json;
using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of scheduled installations. <see cref="PageRequest.Search"/> matches the client's name or code,
/// or the quote number when the term is a number; sortable by <c>date</c> (default, latest first),
/// <c>client</c> and <c>store</c>.
/// </summary>
public class InstallationListQuery : PageRequest
{
    /// <summary>Only installations on or after this day.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Only installations on or before this day.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Only installations whose work-order PDF exists (true) or does not yet (false).</summary>
    public bool? HasReportPdf { get; set; }

    /// <summary>
    /// Only this store's records. It narrows what the caller already sees and never widens it: a store
    /// outside the caller's stores matches nothing.
    /// </summary>
    public int? StoreId { get; set; }
}

/// <summary>A scheduled installation as a row of the list: who, when, which crew, whether the work order exists, which store.</summary>
public record InstallationListItemDto(
    int Id,
    int StoreId,
    string StoreName,
    int QuoteId,
    string QuoteNumber,
    string ClientName,
    string? City,
    DateTime Date,
    string Slot,
    bool HasReportPdf,
    List<InstallerSummaryDto> Installers);

/// <summary>Installer id + name on a scheduled installation.</summary>
public record InstallerSummaryDto(int Id, string Name);

/// <summary>A user currently viewing the shared installation calendar (SignalR presence roster).</summary>
public record CalendarPresenceDto(string Id, string Name);

/// <summary>A scheduled installation as shown on the calendar; <c>RowVersion</c> is the optimistic-concurrency token.</summary>
/// <param name="StoreId">The store the installation belongs to (its quote's store).</param>
/// <param name="HasReportPdf">Whether a work order has been generated; its short-lived link comes from its own endpoint.</param>
/// <param name="RowVersion">Sent back on a reschedule; a mismatch is a 409.</param>
public record ScheduledInstallationDto(
    int Id,
    // The store the installation belongs to (its quote's store).
    int StoreId,
    int QuoteId,
    string QuoteNumber,
    string ClientName,
    string? City,
    DateTime Date,
    string Slot,
    string? Notes,
    // Whether a work-order PDF has been generated; its link comes from GET /api/installations/{id}/pdf-url.
    bool HasReportPdf,
    string RowVersion,
    DateTime? UpdatedAt,
    string? UpdatedBy,
    List<InstallerSummaryDto> Installers,
    // Free-hand floor-plan sketch (vector JSON). Null when never drawn.
    JsonElement? FloorPlanSketch);

/// <summary>Create / update payload for a scheduled installation.</summary>
/// <param name="AcceptConflicts">Goes ahead although someone of the crew is already booked at that time (409 otherwise).</param>
public record UpsertScheduledInstallationRequest(
    int QuoteId,
    DateTime Date,
    string Slot,
    string? Notes,
    List<int> InstallerIds,
    JsonElement? FloorPlanSketch = null,
    bool AcceptConflicts = false);

/// <summary>
/// Lightweight drag-and-drop reschedule from the shared calendar — moves date / time band /
/// crew only, never the linked quote. <see cref="RowVersion"/> is the <c>ConcurrencyToken</c>
/// the caller last saw; a mismatch is a 409.
/// </summary>
/// <param name="AcceptConflicts">Goes ahead although someone of the crew is already booked at that time (409 otherwise).</param>
public record RescheduleInstallationRequest(
    DateTime Date,
    string Slot,
    List<int> InstallerIds,
    string? RowVersion,
    bool AcceptConflicts = false);

/// <summary>Public URL of a generated installation work order.</summary>
public record InstallationPdfResponse(string Url);
