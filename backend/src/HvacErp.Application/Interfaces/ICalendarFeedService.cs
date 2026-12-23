using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>An installer's appointments under a private address, for the calendar on their phone.</summary>
public interface ICalendarFeedService
{
    /// <summary>Gives an installer a new address; the one they had stops working. The key is returned this once and not kept.</summary>
    Task<CalendarFeedKeyDto> CreateAsync(int installerId, CancellationToken cancellationToken = default);

    /// <summary>Takes the address away; nothing happens when there is none.</summary>
    Task RemoveAsync(int installerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The appointments of whoever has <paramref name="key"/>, as an iCalendar file: the last month and the year ahead.
    /// Null when nobody has it, they are retired or their company is suspended.
    /// </summary>
    Task<string?> ReadAsync(string key, string? language, CancellationToken cancellationToken = default);
}
