using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>Days on which nobody should be booked: a holiday or closure of the company, or an installer's leave.</summary>
/// <param name="InstallerId">Whose leave it is; null when the whole company is closed.</param>
/// <param name="InstallerName">Their name.</param>
/// <param name="Name">The holiday, or why the company is closed; null for leave.</param>
/// <param name="FirstDay">The first day off. On the calendar, that of the year shown.</param>
/// <param name="LastDay">The last day off; the same as <c>FirstDay</c> for a single day.</param>
/// <param name="Slot"><c>Morning</c> or <c>Afternoon</c> when only half of a single day is off; null for whole days.</param>
/// <param name="EveryYear">A holiday on the same date each year, from its first day on.</param>
public record DayOffDto(
    int Id,
    int? InstallerId,
    string? InstallerName,
    string? Name,
    DateTime FirstDay,
    DateTime LastDay,
    string? Slot,
    bool EveryYear);

/// <summary>Enters or changes days off.</summary>
/// <param name="InstallerId">Whose leave it is; null when the whole company is closed.</param>
/// <param name="Name">The holiday, or why the company is closed: required for a closure, refused for leave.</param>
/// <param name="FirstDay">The first day off.</param>
/// <param name="LastDay">The last day off, at most a year after the first; omitted for a single day.</param>
/// <param name="Slot"><c>Morning</c> or <c>Afternoon</c> when only half of a single day is off.</param>
/// <param name="EveryYear">For a closure: on the same date each year.</param>
/// <param name="AcceptConflicts">For leave: saves it although they are booked on those days (409 otherwise).</param>
public record SaveDayOffRequest(
    int? InstallerId,
    string? Name,
    DateTime FirstDay,
    DateTime? LastDay = null,
    string? Slot = null,
    bool EveryYear = false,
    bool AcceptConflicts = false);

/// <summary>
/// The days off entered, searchable by the name of the holiday or installer; sortable by <c>firstDay</c> (default)
/// and <c>lastDay</c>.
/// </summary>
public class DayOffQuery : PageRequest
{
    /// <summary>Only those that are not over before this day; a holiday of every year never is.</summary>
    public DateTime? From { get; set; }

    /// <summary>Only the leave of this installer.</summary>
    public int? InstallerId { get; set; }
}
