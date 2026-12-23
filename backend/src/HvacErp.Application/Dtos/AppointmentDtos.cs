using HvacErp.Application.Common;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>Work planned on a day, as the calendar shows it whatever its type.</summary>
/// <param name="Type"><c>Installation</c>, <c>Repair</c> for a visit of a repair, or <c>Block</c> for time reserved without a job.</param>
/// <param name="StoreId">The store of the job, or the one the time was reserved in.</param>
/// <param name="JobId">The quote being installed, or the repair being visited; null for reserved time.</param>
/// <param name="Reference">The job as people name it: the quote number (<c>12/1</c>) or the repair (<c>#45</c>); null for reserved time.</param>
/// <param name="ClientName">Whose job it is; null for reserved time.</param>
/// <param name="City">The city of the quote's installation address, else the client's.</param>
/// <param name="Date">The day it starts.</param>
/// <param name="Slot">The time band it starts in; null for a repair visit some time that day.</param>
/// <param name="Notes">The planner's notes; for reserved time, what it is for.</param>
/// <param name="RowVersion">Sent back when it is moved; a mismatch is a 409.</param>
/// <param name="HalfDays">How long it lasts, in half-days from the start of <c>Slot</c>, when it goes on past that time band; null when it does not.</param>
/// <param name="Status">How far it has come: <c>Planned</c>, <c>EnRoute</c>, <c>InProgress</c>, <c>Done</c> or <c>NotDone</c>. Reserved time stays planned.</param>
/// <param name="StatusReason">Why it was not done.</param>
/// <param name="StatusAt">When it got its status; null while it is only planned.</param>
public record AppointmentDto(
    int Id,
    string Type,
    int StoreId,
    int? JobId,
    string? Reference,
    string? ClientName,
    string? City,
    DateTime Date,
    string? Slot,
    string? Notes,
    string RowVersion,
    List<InstallerSummaryDto> Installers,
    int? HalfDays = null,
    string Status = AppointmentStatusCodes.Planned,
    string? StatusReason = null,
    DateTime? StatusAt = null);

/// <summary>Records how far an appointment has come.</summary>
/// <param name="Status"><c>Planned</c>, <c>EnRoute</c>, <c>InProgress</c>, <c>Done</c> or <c>NotDone</c>; any may follow any, so a mistake can be put right.</param>
/// <param name="Reason">Why it was not done: required for <c>NotDone</c>, at most 500 characters, ignored otherwise.</param>
/// <param name="RowVersion">The <c>RowVersion</c> the caller last saw; a mismatch is a 409.</param>
/// <param name="AcceptConflicts">Takes back <c>NotDone</c> although someone was booked at that time since (409 otherwise).</param>
public record SetAppointmentStatusRequest(
    string Status,
    string? Reason = null,
    string? RowVersion = null,
    bool AcceptConflicts = false);

/// <summary>Moves an appointment on the calendar: its day, time band and people, never the job it is for. A longer one keeps its length.</summary>
/// <param name="Slot">The time band it starts in: optional for a repair visit, required for the others.</param>
/// <param name="InstallerIds">Everyone who goes; at most one for a repair visit, at least one for reserved time.</param>
/// <param name="RowVersion">The <c>RowVersion</c> the caller last saw; a mismatch is a 409.</param>
/// <param name="AcceptConflicts">Goes ahead although someone is not free at that time, or it is a day off (409 otherwise).</param>
public record RescheduleAppointmentRequest(
    DateTime Date,
    string? Slot,
    List<int> InstallerIds,
    string? RowVersion,
    bool AcceptConflicts = false);

/// <summary>
/// The work nobody has planned yet: confirmed quotes without an installation, and open repairs without a visit
/// (those only waiting to be paid are left out). One that was not done does not count, so its job is listed again. Searchable by client name or code, city, or the number of the
/// quote or repair; sortable by <c>priority</c> (default: urgent first, then waiting longest), <c>since</c>,
/// <c>client</c> and <c>city</c>.
/// </summary>
public class UnscheduledJobQuery : PageRequest
{
    /// <summary>Only quotes to install (<c>Installation</c>) or only repairs (<c>Repair</c>).</summary>
    public string? Type { get; set; }
}

/// <summary>A job to plan: a quote to install or a repair to visit.</summary>
/// <param name="Type">The type of appointment it needs: <c>Installation</c> or <c>Repair</c>.</param>
/// <param name="JobId">The quote or the repair.</param>
/// <param name="StoreId">The store of the job, whose installers can go.</param>
/// <param name="Reference">The job as people name it: the quote number (<c>12/1</c>) or the repair (<c>#45</c>).</param>
/// <param name="City">The city of the quote's installation address, else the client's.</param>
/// <param name="Since">Waiting since: when the quote was confirmed, or the repair was entered.</param>
/// <param name="Description">What is wrong, for a repair.</param>
/// <param name="EstimatedHalfDays">How long an installation takes by its quote (<c>GET /api/quotes/{id}/installation-estimate</c>); null for a repair, and without the company's installation times.</param>
public record UnscheduledJobDto(
    string Type,
    int JobId,
    int StoreId,
    string Reference,
    string ClientName,
    string? City,
    bool Urgent,
    DateTime Since,
    string? Description,
    int? EstimatedHalfDays);

/// <summary>Plans a job: the installation of a confirmed quote, or a visit of a repair.</summary>
/// <param name="Type"><c>Installation</c> or <c>Repair</c>.</param>
/// <param name="JobId">The quote or the repair.</param>
/// <param name="Slot">The time band it starts in: required for an installation, optional for a repair visit.</param>
/// <param name="InstallerIds">Everyone who goes; at most one for a repair visit.</param>
/// <param name="AcceptConflicts">Goes ahead although someone is not free at that time, or it is a day off (409 otherwise).</param>
/// <param name="HalfDays">For an installation: how long it lasts, in half-days, when that is more than its time band.</param>
public record ScheduleJobRequest(
    string Type,
    int JobId,
    DateTime Date,
    string? Slot,
    List<int> InstallerIds,
    string? Notes = null,
    bool AcceptConflicts = false,
    int? HalfDays = null);

/// <summary>Reserves someone's time without a job, or changes what is reserved.</summary>
/// <param name="Notes">What it is for, such as a van service or a course; the calendar shows it as the title.</param>
/// <param name="Slot">The time band it starts in.</param>
/// <param name="InstallerIds">Whose time it takes; at least one.</param>
/// <param name="HalfDays">How long it lasts, in half-days, when that is more than its time band.</param>
/// <param name="RowVersion">For a change: the <c>RowVersion</c> the caller last saw; a mismatch is a 409.</param>
/// <param name="AcceptConflicts">Goes ahead although someone is not free at that time, or it is a day off (409 otherwise).</param>
public record SaveTimeBlockRequest(
    string Notes,
    DateTime Date,
    string Slot,
    List<int> InstallerIds,
    int? HalfDays = null,
    string? RowVersion = null,
    bool AcceptConflicts = false);
