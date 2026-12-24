namespace HvacErp.Application.Dtos;

/// <summary>
/// The light-hearted side of a period: null for what there is nothing to tell about. A yes is the first confirmation of a
/// quote number, whichever of its versions and revisions got it.
/// </summary>
/// <param name="Installed">Null without a unit whose power is known.</param>
/// <param name="FavouriteWeekday">Null with fewer than five yeses, which say nothing of a habit.</param>
/// <param name="LongestStreak">Null when no two working days in a row had a yes.</param>
/// <param name="MostRemade">Null when no quote was made over more than once.</param>
/// <param name="LowGwpShare">Of the outdoor units sold with a known gas, those under a GWP of 750, from 0 to 1.</param>
public record FunFactsDto(DateOnly From, DateOnly To, InstalledPowerDto? Installed, FavouriteWeekdayDto? FavouriteWeekday,
    RecordDayDto? RecordDay, WinningStreakDto? LongestStreak, FastestYesDto? FastestYes, MostRemadeQuoteDto? MostRemade, double? LowGwpShare);

/// <summary>The outdoor units of the quotes first installed in the period, up to today.</summary>
/// <param name="Btu">Their rated power together, in BTU/h.</param>
public record InstalledPowerDto(decimal Btu, int Units);

/// <summary>The day of the week with the most yeses.</summary>
/// <param name="Count">Those on that day, of <paramref name="Total"/>.</param>
public record FavouriteWeekdayDto(DayOfWeek Day, int Count, int Total);

/// <summary>The day whose yeses are worth the most, at their final price.</summary>
public record RecordDayDto(DateOnly Date, int Count, decimal Value);

/// <summary>Days in a row with a yes. A weekend without one does not end it, and only days with one count.</summary>
public record WinningStreakDto(DateOnly From, DateOnly To, int Days);

/// <summary>The yes that came soonest after the first quote of its number.</summary>
/// <param name="Reference">The quote that got it, as <c>12/1</c>.</param>
public record FastestYesDto(int QuoteId, string Reference, double Hours);

/// <summary>The quote with the most versions and revisions between the first one and its yes.</summary>
/// <param name="Reference">The quote that got it, as <c>12/2.1</c>.</param>
public record MostRemadeQuoteDto(int QuoteId, string Reference, int Remakes);
