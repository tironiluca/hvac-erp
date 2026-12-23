namespace HvacErp.Application.Dtos;

/// <summary>Work planned on a day, as the calendar shows it whatever its type.</summary>
/// <param name="Type"><c>Installation</c>, or <c>Repair</c> for a visit of a repair.</param>
/// <param name="StoreId">The store of the job.</param>
/// <param name="JobId">The quote being installed, or the repair being visited.</param>
/// <param name="Reference">The job as people name it: the quote number (<c>12/1</c>) or the repair (<c>#45</c>).</param>
/// <param name="City">The city of the quote's installation address, else the client's.</param>
/// <param name="Slot">The time band; null for a repair visit, which has only a day.</param>
/// <param name="RowVersion">Sent back when it is moved; a mismatch is a 409.</param>
public record AppointmentDto(
    int Id,
    string Type,
    int StoreId,
    int JobId,
    string Reference,
    string ClientName,
    string? City,
    DateTime Date,
    string? Slot,
    string? Notes,
    string RowVersion,
    List<InstallerSummaryDto> Installers);

/// <summary>Moves an appointment on the calendar: its day, time band and people, never the job it is for.</summary>
/// <param name="Slot">Required for an installation; null for a repair visit.</param>
/// <param name="InstallerIds">Everyone who goes; at most one for a repair visit.</param>
/// <param name="RowVersion">The <c>RowVersion</c> the caller last saw; a mismatch is a 409.</param>
/// <param name="AcceptConflicts">Goes ahead although someone is already booked at that time (409 otherwise).</param>
public record RescheduleAppointmentRequest(
    DateTime Date,
    string? Slot,
    List<int> InstallerIds,
    string? RowVersion,
    bool AcceptConflicts = false);
