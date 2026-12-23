using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// An installer's appointments for the calendar on their phone: an Admin makes the private address, and whoever has it can
/// read them. Its key is a password: it must not reach logs, traces or error reports (<see cref="Path"/>).
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin/installers/{id:int}/calendar-feed")]
public class CalendarFeedsController(ICalendarFeedService feeds) : ControllerBase
{
    /// <summary>What the address of every feed starts with; the key follows.</summary>
    public const string Path = "/api/calendar-feeds";

    /// <summary>
    /// Gives an installer a private address for their appointments, <c>/api/calendar-feeds/{key}.ics</c>; the one they had
    /// stops working. The key is in this answer only: it is not kept and cannot be asked for again.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<CalendarFeedKeyDto>> Create(int id, CancellationToken cancellationToken) =>
        Ok(await feeds.CreateAsync(id, cancellationToken));

    /// <summary>Takes the address away: the calendars that use it get nothing more.</summary>
    [HttpDelete]
    public async Task<IActionResult> Remove(int id, CancellationToken cancellationToken)
    {
        await feeds.RemoveAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Anonymous: the appointments of the installer with this key as an iCalendar file, from a month ago to a year ahead,
    /// in Italian with <c>?lang=it</c> and in English otherwise. 404 when nobody has the key.
    /// </summary>
    [HttpGet(Path + "/{key}.ics")]
    [AllowAnonymous]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Client)]
    [Produces("text/calendar")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Read(string key, [FromQuery] string? lang, CancellationToken cancellationToken) =>
        await feeds.ReadAsync(key, lang, cancellationToken) is { } file
            ? Content(file, "text/calendar", Encoding.UTF8)
            : NotFound();
}
