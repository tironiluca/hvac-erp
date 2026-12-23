using HvacErp.Application.Common;

namespace HvacErp.Application.Scheduling;

/// <summary>Who a repair visit may be planned with on the calendar: at most one installer.</summary>
internal static class VisitPlan
{
    /// <summary>The visit's installer, null for none; refuses a second person.</summary>
    public static int? InstallerOf(IEnumerable<int> installerIds)
    {
        var people = installerIds.Distinct().ToList();
        return people.Count switch
        {
            0 => null,
            1 => people[0],
            _ => throw new BusinessRuleException("A repair visit has one installer."),
        };
    }
}
