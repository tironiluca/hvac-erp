namespace HvacErp.Application.Dtos;

/// <summary>
/// How long the company's crews take to install what a quote has. All zero until its Admin enters them, and then
/// there is no estimate.
/// </summary>
/// <param name="OutdoorUnitHours">A crew's hours for one outdoor unit.</param>
/// <param name="IndoorUnitHours">A crew's hours for one indoor unit, its pipes included.</param>
/// <param name="PreparedIndoorUnitHours">The same where the pipes are already in the wall; null: no less.</param>
/// <param name="AirOutletHours">A crew's hours for one air outlet of a ducted unit.</param>
/// <param name="HoursPerDay">The hours a crew works in a day.</param>
public record InstallationTimesDto(
    decimal OutdoorUnitHours,
    decimal IndoorUnitHours,
    decimal? PreparedIndoorUnitHours,
    decimal AirOutletHours,
    decimal HoursPerDay);

/// <summary>How long the installation of a quote takes a crew; both null when the company has not said how long its work takes.</summary>
/// <param name="Hours">The units, the air outlets and the extras of the quote, each times its hours.</param>
/// <param name="HalfDays">The same in half-days of the calendar, begun ones counted whole: at least one, at most the longest an appointment may be.</param>
public record InstallationEstimateDto(decimal? Hours, int? HalfDays);
