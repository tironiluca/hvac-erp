using HvacErp.Application.Common;

namespace HvacErp.Application.Scheduling;

/// <summary>What a repair visit may be planned with on the calendar: a day, and at most one installer.</summary>
internal static class VisitPlan
{
    /// <summary>The visit's installer, null for none; refuses a time band or a second person.</summary>
    public static int? InstallerOf(string? slot, IEnumerable<int> installerIds)
    {
        if (slot is not null)
        {
            throw new BusinessRuleException("A repair visit is planned for a day, without a time of day.");
        }

        var people = installerIds.Distinct().ToList();
        return people.Count switch
        {
            0 => null,
            1 => people[0],
            _ => throw new BusinessRuleException("A repair visit has one installer."),
        };
    }
}
