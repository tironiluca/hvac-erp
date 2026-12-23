using HvacErp.Application.Common;
using HvacErp.Application.Pdf;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Tests.Scheduling;

/// <summary>When an appointment is: the one form its length is stored in, and the days it takes.</summary>
public class PlannedTimeTests
{
    private static readonly DateTime Monday = new(2026, 7, 20, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Morning", null, "Morning", null, "Mon Morning")]
    [InlineData("Morning", 1, "Morning", null, "Mon Morning")]
    [InlineData("Morning", 2, "FullDay", null, "Mon FullDay")]
    [InlineData("Morning", 3, "FullDay", 3, "Mon FullDay, Tue Morning")]
    [InlineData("FullDay", 2, "FullDay", null, "Mon FullDay")]
    [InlineData("FullDay", 4, "FullDay", 4, "Mon FullDay, Tue FullDay")]
    [InlineData("FullDay", 5, "FullDay", 5, "Mon FullDay, Tue FullDay, Wed Morning")]
    [InlineData("Afternoon", 1, "Afternoon", null, "Mon Afternoon")]
    [InlineData("Afternoon", 2, "Afternoon", 2, "Mon Afternoon, Tue Morning")]
    [InlineData("Afternoon", 3, "Afternoon", 3, "Mon Afternoon, Tue FullDay")]
    [InlineData("Evening", 1, "Evening", null, "Mon Evening")]
    [InlineData(null, null, null, null, "Mon ")]
    public void A_length_is_counted_from_the_time_it_starts(string? slot, int? halfDays, string? stored, int? length, string days)
    {
        var when = PlannedTime.Of(Monday.AddHours(9), slot, halfDays);

        Assert.Equal((stored, length), (when.Slot, when.HalfDays));
        Assert.Equal(days, string.Join(", ", when.Days().Select(d => $"{d.Day.DayOfWeek.ToString()[..3]} {d.Slot}")));
        Assert.Equal(when.Days().Last().Day, when.LastDay);
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData("FullDay", 1)]
    [InlineData("Morning", 0)]
    [InlineData("Morning", PlannedTime.MaxDays * 2 + 1)]
    [InlineData("Evening", 2)]
    public void A_length_that_is_none_is_refused(string? slot, int halfDays) =>
        Assert.Throws<BusinessRuleException>(() => PlannedTime.Of(Monday, slot, halfDays));

    [Theory]
    [InlineData(null, null, "20/07/2026")]
    [InlineData("Morning", null, "20/07/2026 — MATTINA")]
    [InlineData("FullDay", 5, "20/07/2026 FULLDAY – 22/07/2026 MATTINA")]
    public void The_work_order_prints_from_where_it_starts_to_where_it_ends(string? slot, int? halfDays, string expected)
    {
        var context = new PdfRenderContext(
            PdfTemplateDefaults.Default(PdfDocumentType.Installation), "HVAC ERP", null, new Dictionary<string, string> { ["Morning"] = "Mattina" });

        Assert.Equal(expected, context.Print(PlannedTime.Of(Monday, slot, halfDays)));
    }
}
