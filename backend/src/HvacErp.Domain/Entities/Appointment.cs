using HvacErp.Domain.Enums;

namespace HvacErp.Domain.Entities;

/// <summary>
/// Work planned on a day: who goes where, when. One table for every kind, so whether an
/// installer is free is one question; what a kind adds is on its own class.
/// </summary>
public abstract class Appointment : IStoreOwned
{
    public int TenantId { get; set; }

    /// <summary>The store of the quote or repair it is for; for a <see cref="TimeBlock"/>, the one it was made in.</summary>
    public int StoreId { get; set; }

    public int Id { get; set; }

    /// <summary>The calendar day, stored as midnight UTC.</summary>
    public DateTime Date { get; set; }

    /// <summary><see cref="Entities.DaySlot"/> lookup code (<see cref="DaySlotCodes"/>); null when only the day is known.</summary>
    public string? Slot { get; set; }

    /// <summary>
    /// How long it lasts, in half-days from the start of <see cref="Slot"/>, when it goes on past that time
    /// band: three from <see cref="DaySlotCodes.FullDay"/> end at noon the next day. Null: that band only.
    /// </summary>
    public int? HalfDays { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// How far it has come (<see cref="AppointmentStatusCodes"/>). Only the current one is kept: a second attempt
    /// is an appointment of its own. A <see cref="TimeBlock"/> stays planned.
    /// </summary>
    public string Status { get; private set; } = AppointmentStatusCodes.Planned;

    /// <summary>Why it was not done; null for every other status.</summary>
    public string? StatusReason { get; private set; }

    /// <summary>When it got its status; null while it has only been planned.</summary>
    public DateTime? StatusAt { get; private set; }

    /// <summary>The longest <see cref="StatusReason"/>.</summary>
    public const int StatusReasonMaxLength = 500;

    /// <summary>Done or not done: a record of what happened, which no longer moves.</summary>
    public bool IsOver => Status is AppointmentStatusCodes.Done or AppointmentStatusCodes.NotDone;

    /// <summary>
    /// Optimistic-concurrency token, regenerated on every write. The shared calendar echoes the
    /// value it last saw when rescheduling; a mismatch (someone else moved the appointment first)
    /// surfaces as a 409 so the client can refresh rather than silently clobber the other edit.
    /// </summary>
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();

    /// <summary>When the appointment was last moved/edited, and by whom (Supabase email / user id).</summary>
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ICollection<AppointmentInstaller> Installers { get; set; } = new List<AppointmentInstaller>();

    /// <summary>Records how far it has come, and for <see cref="AppointmentStatusCodes.NotDone"/> why it was not done.</summary>
    public void Reach(string status, string? reason, DateTime at)
    {
        Status = status;
        StatusReason = status == AppointmentStatusCodes.NotDone ? reason : null;
        StatusAt = status == AppointmentStatusCodes.Planned ? null : at;
    }

    /// <summary>Marks a write: a new <see cref="ConcurrencyToken"/>, and who made it when.</summary>
    public void Touch(string? by)
    {
        ConcurrencyToken = Guid.NewGuid();
        UpdatedAt = DateTime.UtcNow;
        UpdatedBy = by;
    }
}

/// <summary>A confirmed quote scheduled for on-site installation. Always has a <see cref="Appointment.Slot"/>.</summary>
public class ScheduledInstallation : Appointment
{
    public ScheduledInstallation() => Slot = DaySlotCodes.Morning;

    public int QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;

    /// <summary>Storage path of the last generated work-order PDF (a private document), or null when none was generated.</summary>
    public string? ReportPdfPath { get; set; }

    /// <summary>Free-hand floor-plan sketch as vector JSON (see <see cref="Quote.FloorPlanSketchJson"/>); <c>jsonb</c>. Null when never drawn.</summary>
    public string? FloorPlanSketchJson { get; set; }
}

/// <summary>A visit planned for a repair, with at most one installer; without a <see cref="Appointment.Slot"/> it is some time that day.</summary>
public class RepairScheduleEntry : Appointment
{
    public int RepairId { get; set; }
    public Repair Repair { get; set; } = null!;
}

/// <summary>
/// Time reserved without a job, such as a van service or a course: who is taken, when, and in
/// <see cref="Appointment.Notes"/> what for. Always has a <see cref="Appointment.Slot"/> and someone it is for.
/// </summary>
public class TimeBlock : Appointment
{
    /// <summary>The longest text of what it is for, which the calendar shows as its title.</summary>
    public const int NotesMaxLength = 200;

    public TimeBlock() => Slot = DaySlotCodes.Morning;
}

/// <summary>Crew assignment join — an installer working a given appointment.</summary>
public class AppointmentInstaller : ITenantOwned
{
    public int TenantId { get; set; }

    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    public int InstallerId { get; set; }
    public Installer Installer { get; set; } = null!;
}
