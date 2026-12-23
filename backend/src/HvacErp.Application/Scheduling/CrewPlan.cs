using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>Puts a time and any number of installers on an appointment: an installation, or time reserved.</summary>
internal static class CrewPlan
{
    private const string ChangedMeanwhile = "This appointment was changed by someone else — your calendar has been refreshed.";

    /// <summary>From here to the commit nobody else books anyone in this company, so who was free stays free.</summary>
    public static Task<IExclusiveTransaction> BeginPlanningAsync(this IAppDbContext context, CancellationToken cancellationToken) =>
        context.BeginExclusiveAsync(ExclusiveScope.FieldSchedule, context.Tenant.RequireTenantId(), cancellationToken);

    /// <summary>
    /// The caller changes what it last saw as <paramref name="rowVersion"/>; refused when someone else changed it
    /// since, so the calendar can go back and refresh. Not asked without a version.
    /// </summary>
    public static void EnsureUnchangedSince(this Appointment appointment, string? rowVersion)
    {
        if (Guid.TryParse(rowVersion, out var seen) && seen != appointment.ConcurrencyToken)
        {
            throw new ConflictException(ChangedMeanwhile);
        }
    }

    /// <summary>
    /// What is over stays as it was: its time and people are the record of what happened. Another attempt is planned
    /// anew, or its status is taken back first.
    /// </summary>
    public static void EnsureNotOver(this Appointment appointment)
    {
        if (appointment.IsOver)
        {
            throw new BusinessRuleException("This appointment is over. To change when or who, set it back to planned, or plan another one.");
        }
    }

    /// <summary>The time band asked for, which only a repair visit may leave open.</summary>
    public static string RequiredSlot(string? slot) => slot ?? throw new BusinessRuleException("Choose the time of day it starts.");

    /// <summary>Someone was on their way, or at work: not to the time it is moved to.</summary>
    public static void StartOverWhenMoved(this Appointment appointment, PlannedTime when)
    {
        if (appointment.Date.Date != when.Date.Date || appointment.Slot != when.Slot)
        {
            appointment.Reach(AppointmentStatusCodes.Planned, null, default);
        }
    }

    /// <summary>
    /// Replaces the time and installers of an appointment and saves it. Installers it already had may stay
    /// although retired, or moved to another store, since; newly added ones must be offered in its store.
    /// </summary>
    public static async Task SaveCrewPlanAsync(
        this IAppDbContext context, Appointment appointment, PlannedTime when, IReadOnlyCollection<int> installerIds,
        bool acceptConflicts, string? by, CancellationToken cancellationToken)
    {
        await using var plan = await context.BeginPlanningAsync(cancellationToken);
        var previous = appointment.Installers.Select(i => i.InstallerId).ToList();
        context.AppointmentInstallers.RemoveRange(appointment.Installers);
        appointment.Installers.Clear();
        await context.PlanCrewAsync(appointment, when, installerIds, acceptConflicts, by, cancellationToken, previous);
        await context.SaveCalendarChangeAsync(cancellationToken);
        await plan.CommitAsync(cancellationToken);
    }

    /// <summary>Saves; a change someone else saved in the meantime is a conflict rather than overwritten.</summary>
    public static async Task SaveCalendarChangeAsync(this IAppDbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(ChangedMeanwhile);
        }
    }

    /// <summary>
    /// Puts time and installers on the appointment, without saving it. Someone not free at that time, or a closed day, is refused
    /// unless <paramref name="acceptConflicts"/>; an edit that leaves the time alone asks only about whom it adds.
    /// Call it inside <see cref="BeginPlanningAsync"/>.
    /// </summary>
    /// <param name="previous">Who was on it before the change; null for a new appointment.</param>
    public static async Task PlanCrewAsync(
        this IAppDbContext context, Appointment appointment, PlannedTime when, IReadOnlyCollection<int> installerIds,
        bool acceptConflicts, string? by, CancellationToken cancellationToken, IReadOnlyCollection<int>? previous = null)
    {
        var moved = previous is null || appointment.Date.Date != when.Date.Date
            || appointment.Slot != when.Slot || appointment.HalfDays != when.HalfDays;
        if (moved || !previous!.ToHashSet().SetEquals(installerIds))
        {
            appointment.EnsureNotOver();
        }

        appointment.StartOverWhenMoved(when);
        // A retired slot the appointment already has may stay on it.
        await context.DaySlots.EnsureOfferedCodeAsync(when.Slot!, appointment.Slot, "day slot", cancellationToken);
        appointment.Date = when.Date;
        appointment.Slot = when.Slot;
        appointment.HalfDays = when.HalfDays;

        await context.EnsureOfferedInstallersAsync(installerIds, previous ?? [], appointment.StoreId, cancellationToken);
        if (!acceptConflicts)
        {
            await context.EnsureFreeAsync(
                moved ? installerIds : installerIds.Except(previous!).ToList(), when, visit: false, appointment.Id, newTime: moved, cancellationToken);
        }

        foreach (var installerId in installerIds.Distinct())
        {
            appointment.Installers.Add(new AppointmentInstaller { InstallerId = installerId });
        }

        appointment.Touch(by);
    }
}
