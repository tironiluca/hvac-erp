using System.Globalization;
using System.Text;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>An appointment as someone's own calendar shows it. The client's phone and the planner's notes are left out: the calendar's provider keeps a copy.</summary>
/// <param name="Type">One of <see cref="AppointmentTypeCodes"/>.</param>
/// <param name="Reference">The quote or repair, as people name it; null for reserved time.</param>
/// <param name="Title">The client; for reserved time, what it is for.</param>
/// <param name="Place">The address of the job.</param>
/// <param name="Others">Who else goes.</param>
public sealed record FeedAppointment(
    int Id, string Type, PlannedTime Time, string? Reference, string? Title, string? Place, IReadOnlyList<string> Others, DateTime? ChangedAt);

/// <summary>
/// Writes appointments as an iCalendar file (RFC 5545), which phones and mail programs subscribe to. An appointment has
/// a day and a time band, not hours, so each is an event of whole days with the time band in its title: no hour is made
/// up, and no time zone can move it.
/// </summary>
public static class CalendarFeed
{
    private sealed record Words(
        string Installation, string Repair, string Reserved, string Morning, string Afternoon, string FromAfternoon, string UntilNoon, string With);

    private static readonly Words English = new(
        "Installation", "Repair", "Reserved", "morning", "afternoon", "from the afternoon", "until noon of the last day", "With");

    private static readonly Words Italian = new(
        "Installazione", "Riparazione", "Riservato", "mattina", "pomeriggio", "dal pomeriggio", "fino a mezzogiorno dell’ultimo giorno", "Con");

    /// <summary>The file, in Italian for <paramref name="language"/> <c>it</c> and in English otherwise.</summary>
    /// <param name="name">What the calendar is called where it is added.</param>
    public static string Write(string name, IEnumerable<FeedAppointment> appointments, string? language, DateTime now)
    {
        var words = language == "it" ? Italian : English;
        var file = new StringBuilder();
        void Line(string property, string value) => Fold(file, $"{property}:{value}");

        Line("BEGIN", "VCALENDAR");
        Line("VERSION", "2.0");
        Line("PRODID", "-//HVAC ERP//Calendar//EN");
        Line("CALSCALE", "GREGORIAN");
        Line("METHOD", "PUBLISH");
        Line("X-WR-CALNAME", Escape(name));
        Line("REFRESH-INTERVAL;VALUE=DURATION", "PT1H");
        Line("X-PUBLISHED-TTL", "PT1H");
        foreach (var appointment in appointments)
        {
            Line("BEGIN", "VEVENT");
            Line("UID", $"appointment-{appointment.Id}@hvac-erp");
            Line("DTSTAMP", Stamp(appointment.ChangedAt ?? now));
            Line("DTSTART;VALUE=DATE", Day(appointment.Time.Date));
            Line("DTEND;VALUE=DATE", Day(appointment.Time.LastDay.AddDays(1))); // the first day after it
            Line("SUMMARY", Escape(Title(appointment, words)));
            if (!string.IsNullOrWhiteSpace(appointment.Place))
            {
                Line("LOCATION", Escape(appointment.Place));
            }
            if (appointment.Others.Count > 0)
            {
                Line("DESCRIPTION", Escape($"{words.With}: {string.Join(", ", appointment.Others)}"));
            }
            Line("END", "VEVENT");
        }
        Line("END", "VCALENDAR");
        return file.ToString();
    }

    private static string Title(FeedAppointment appointment, Words words)
    {
        var job = appointment.Type switch
        {
            AppointmentTypeCodes.Installation => $"{words.Installation} {appointment.Reference}",
            AppointmentTypeCodes.Repair => $"{words.Repair} {appointment.Reference}",
            _ => words.Reserved,
        };
        var days = appointment.Time.Days().ToList();
        string?[] parts = days.Count == 1
            ? [days[0].Slot switch { DaySlotCodes.Morning => words.Morning, DaySlotCodes.Afternoon => words.Afternoon, _ => null }]
            : [days[0].Slot == DaySlotCodes.Afternoon ? words.FromAfternoon : null, days[^1].Slot == DaySlotCodes.Morning ? words.UntilNoon : null];
        var when = string.Join(", ", parts.Where(p => p is not null));
        return $"{job}: {appointment.Title}{(when.Length > 0 ? $" ({when})" : null)}";
    }

    private static string Day(DateTime day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Stamp(DateTime at) => at.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Text as the format wants it; a line break someone typed cannot start a property of its own.</summary>
    private static string Escape(string text) => text
        .Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
        .Replace("\r\n", "\\n").Replace('\r', '\n').Replace("\n", "\\n");

    /// <summary>A line has at most 75 bytes; what is longer goes on after a line break and a space, never inside a character.</summary>
    private static void Fold(StringBuilder file, string line)
    {
        var bytes = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > 75)
            {
                file.Append("\r\n ");
                bytes = 1;
            }
            file.Append(rune.ToString());
            bytes += rune.Utf8SequenceLength;
        }
        file.Append("\r\n");
    }
}
