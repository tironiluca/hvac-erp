using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>
/// When an appointment is: the day and time band it starts in and, when it goes on past that band, how many
/// half-days it lasts, one after the other. Work with a break in between is several appointments.
/// </summary>
/// <param name="Slot">The time band of the first day; null when only the day is known.</param>
/// <param name="HalfDays">Null when it is over with its first time band.</param>
public readonly record struct PlannedTime(DateTime Date, string? Slot, int? HalfDays)
{
    /// <summary>The longest one appointment may be, in days (also <c>ck_appointments_half_days</c>).</summary>
    public const int MaxDays = 14;

    /// <summary>The time of an appointment as stored.</summary>
    public static PlannedTime Of(Appointment appointment) => new(appointment.Date, appointment.Slot, appointment.HalfDays);

    /// <summary>
    /// The time asked for, in the one form it is stored in: a morning that goes on is a full day, and a length
    /// that says no more than the time band is left out. Refuses a length that is none.
    /// </summary>
    public static PlannedTime Of(DateTime date, string? slot, int? halfDays)
    {
        if (halfDays is not { } length)
        {
            return new PlannedTime(date, slot, null);
        }

        if (slot is null)
        {
            throw new BusinessRuleException("Choose the time of day the work starts.");
        }

        if (length is < 1 or > MaxDays * 2)
        {
            throw new BusinessRuleException($"An appointment lasts from half a day to {MaxDays} days.");
        }

        return (slot, length) switch
        {
            (DaySlotCodes.Morning or DaySlotCodes.FullDay, 2) => new PlannedTime(date, DaySlotCodes.FullDay, null),
            (DaySlotCodes.Morning, > 2) => new PlannedTime(date, DaySlotCodes.FullDay, length),
            (DaySlotCodes.FullDay, 1) => throw new BusinessRuleException("A full day is two half-days."),
            (DaySlotCodes.FullDay or DaySlotCodes.Afternoon, > 1) => new PlannedTime(date, slot, length),
            (_, 1) => new PlannedTime(date, slot, null),
            _ => throw new BusinessRuleException("Only a morning, an afternoon or a full day can go on for longer."),
        };
    }

    /// <summary>The last calendar day it takes.</summary>
    public DateTime LastDay => Date.Date.AddDays(DaysAfterTheFirst);

    private int DaysAfterTheFirst => HalfDays is { } length ? (length - 1 + FirstHalf) / 2 : 0;

    private int FirstHalf => Slot == DaySlotCodes.Afternoon ? 1 : 0;

    /// <summary>Each day it takes, with the time band it takes of it.</summary>
    public IEnumerable<(DateTime Day, string? Slot)> Days()
    {
        yield return (Date.Date, Slot);
        for (var day = 1; day <= DaysAfterTheFirst; day++)
        {
            var endsAtNoon = day * 2 + 1 == FirstHalf + HalfDays;
            yield return (Date.Date.AddDays(day), endsAtNoon ? DaySlotCodes.Morning : DaySlotCodes.FullDay);
        }
    }
}

/// <summary>Finding appointments by the days they take.</summary>
public static class PlannedTimeQueries
{
    /// <summary>
    /// The appointments that take a day from <paramref name="from"/> until before <paramref name="to"/>,
    /// those that began earlier and still go on included.
    /// </summary>
    public static IQueryable<T> TakingDays<T>(this IQueryable<T> appointments, DateTime from, DateTime to) where T : Appointment
    {
        // The first bound is for the index on the date: nothing that began before it can still go on.
        var earliest = from.AddDays(-PlannedTime.MaxDays);
        return appointments.Where(a => a.Date >= earliest && a.Date < to).TakingDaysFrom(from);
    }

    /// <summary>The appointments whose last day is <paramref name="from"/> or later (<see cref="PlannedTime.LastDay"/> in SQL).</summary>
    public static IQueryable<T> TakingDaysFrom<T>(this IQueryable<T> appointments, DateTime from) where T : Appointment =>
        // In hours, which a daylight-saving change in the database's time zone does not stretch.
        appointments.Where(a => a.Date >= from || (a.HalfDays != null
            && a.Date.AddHours((a.HalfDays.Value - 1 + (a.Slot == DaySlotCodes.Afternoon ? 1 : 0)) / 2 * 24) >= from));

    /// <summary>The appointments whose last day is before <paramref name="day"/>: all but those of <see cref="TakingDaysFrom{T}"/>.</summary>
    public static IQueryable<T> OverBefore<T>(this IQueryable<T> appointments, DateTime day) where T : Appointment =>
        appointments.Where(a => a.Date < day && (a.HalfDays == null
            || a.Date.AddHours((a.HalfDays.Value - 1 + (a.Slot == DaySlotCodes.Afternoon ? 1 : 0)) / 2 * 24) < day));
}
