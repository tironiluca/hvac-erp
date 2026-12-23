using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>The company's holidays and closures, and its installers' leave: days on which planning asks first.</summary>
public interface IDayOffService
{
    /// <summary>
    /// The days off that touch the window, by day; a holiday of every year on its date in the years shown. The window
    /// is limited like the calendar's.
    /// </summary>
    Task<List<DayOffDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The entries as they were made, one page at a time.</summary>
    Task<PagedResult<DayOffDto>> ListAsync(DayOffQuery request, CancellationToken cancellationToken = default);

    /// <summary>Enters days off; leave is refused when the installer is booked on them unless the request accepts it.</summary>
    Task<DayOffDto> CreateAsync(SaveDayOffRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes them; the bookings are asked about again only when the days or the person change.</summary>
    Task<DayOffDto> UpdateAsync(int id, SaveDayOffRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes them.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
