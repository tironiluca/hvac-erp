using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of scheduled installations. <see cref="PageRequest.Search"/> matches the client's name or code,
/// or the quote number when the term is a number; sortable by <c>date</c> (default, latest first),
/// <c>client</c> and <c>store</c>.
/// </summary>
public class InstallationListQuery : PageRequest
{
    /// <summary>Only the installations of this quote.</summary>
    public int? QuoteId { get; set; }

    /// <summary>Only installations on or after this day, one still going on included.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Only installations that start on or before this day.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Only installations with this status: <c>Planned</c>, <c>EnRoute</c>, <c>InProgress</c>, <c>Done</c> or <c>NotDone</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Only installations whose work-order PDF exists (true) or does not yet (false).</summary>
    public bool? HasReportPdf { get; set; }

    /// <summary>
    /// Only this store's records. It narrows what the caller already sees and never widens it: a store
    /// outside the caller's stores matches nothing.
    /// </summary>
    public int? StoreId { get; set; }

    /// <summary>Only those that need someone to step in, by the kind <c>LateInstallations</c> of <c>GET /api/dashboard/attention</c>.</summary>
    public string? Attention { get; set; }

    /// <summary>With <see cref="Attention"/>: the caller's calendar day (a date-only value); today in UTC when left out.</summary>
    public DateTime? Today { get; set; }
}

/// <summary>A scheduled installation as a row of the list: who, when, which crew, whether the work order exists, which store.</summary>
/// <param name="HalfDays">How long it lasts, in half-days from the start of <c>Slot</c>, when it goes on past that time band.</param>
/// <param name="Status">How far it has come, as on the calendar.</param>
/// <param name="StatusReason">Why it was not done.</param>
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
    List<InstallerSummaryDto> Installers,
    int? HalfDays,
    string Status,
    string? StatusReason);

/// <summary>Installer id + name on a scheduled installation.</summary>
public record InstallerSummaryDto(int Id, string Name);

/// <summary>A user currently viewing the shared installation calendar (SignalR presence roster).</summary>
public record CalendarPresenceDto(string Id, string Name);

/// <summary>A scheduled installation as shown on the calendar; <c>RowVersion</c> is the optimistic-concurrency token.</summary>
/// <param name="StoreId">The store the installation belongs to (its quote's store).</param>
/// <param name="HasReportPdf">Whether a work order has been generated; its short-lived link comes from its own endpoint.</param>
/// <param name="RowVersion">Sent back on a reschedule; a mismatch is a 409.</param>
/// <param name="HalfDays">How long it lasts, in half-days from the start of <c>Slot</c>, when it goes on past that time band.</param>
/// <param name="Status">How far it has come, as on the calendar; set with <c>PATCH /api/appointments/{id}/status</c>.</param>
/// <param name="StatusReason">Why it was not done.</param>
/// <param name="StatusAt">When it got its status; null while it is only planned.</param>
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
    JsonElement? FloorPlanSketch,
    int? HalfDays = null,
    string Status = AppointmentStatusCodes.Planned,
    string? StatusReason = null,
    DateTime? StatusAt = null);

/// <summary>Create / update payload for a scheduled installation.</summary>
/// <param name="Slot">The time band it starts in.</param>
/// <param name="AcceptConflicts">Goes ahead although someone of the crew is not free at that time, or it is a day off (409 otherwise).</param>
/// <param name="HalfDays">How long it lasts, in half-days, when that is more than its time band; at most 14 days.</param>
/// <param name="Another">
/// The quote may already have an installation (one that was not done does not count): this is one more, for work with a break in between. Without it that is
/// refused, so two people do not plan the same job twice.
/// </param>
public record UpsertScheduledInstallationRequest(
    int QuoteId,
    DateTime Date,
    string Slot,
    string? Notes,
    List<int> InstallerIds,
    JsonElement? FloorPlanSketch = null,
    bool AcceptConflicts = false,
    int? HalfDays = null,
    bool Another = false);

/// <summary>
/// Lightweight drag-and-drop reschedule from the shared calendar — moves date / time band /
/// crew only, never the linked quote. <see cref="RowVersion"/> is the <c>ConcurrencyToken</c>
/// the caller last saw; a mismatch is a 409. A longer one keeps its length.
/// </summary>
/// <param name="AcceptConflicts">Goes ahead although someone of the crew is not free at that time, or it is a day off (409 otherwise).</param>
public record RescheduleInstallationRequest(
    DateTime Date,
    string Slot,
    List<int> InstallerIds,
    string? RowVersion,
    bool AcceptConflicts = false);

/// <summary>Public URL of a generated installation work order.</summary>
public record InstallationPdfResponse(string Url);
