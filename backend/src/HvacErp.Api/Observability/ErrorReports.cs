using HvacErp.Api.Controllers;

namespace HvacErp.Api.Observability;

/// <summary>What an error report must not carry to the service that collects them.</summary>
public static class ErrorReports
{
    /// <summary>The report without the key of a calendar feed, which is part of the address that was asked for.</summary>
    public static SentryEvent WithoutKeys(SentryEvent report)
    {
        if (report.Request.Url?.IndexOf(CalendarFeedsController.Path, StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
        {
            report.Request.Url = report.Request.Url[..(at + CalendarFeedsController.Path.Length)];
        }
        return report;
    }
}
