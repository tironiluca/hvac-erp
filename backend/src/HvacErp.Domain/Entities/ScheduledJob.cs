namespace HvacErp.Domain.Entities;

/// <summary>
/// The schedule and last outcome of one background job (<c>scheduled_jobs</c>, one row per job name).
/// Shared by the whole deployment: the job runner of any API instance claims a due row for a while
/// (<see cref="LockedBy"/> / <see cref="LockedUntil"/>), runs the job and writes the outcome back, so
/// a job runs on one instance at a time. The jobs themselves are code; the row only says when.
/// </summary>
public class ScheduledJob
{
    /// <summary>The job's stable name (e.g. <c>erp-export</c>); the key.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>When the job is next due. "Run now" sets it to the present.</summary>
    public DateTime NextRunAt { get; set; }

    /// <summary>The runner holding the job while it runs; null when nobody does.</summary>
    public string? LockedBy { get; set; }

    /// <summary>Until when <see cref="LockedBy"/> holds it: past this, another runner may take over.</summary>
    public DateTime? LockedUntil { get; set; }

    public DateTime? LastStartedAt { get; set; }

    public DateTime? LastFinishedAt { get; set; }

    /// <summary>One of <see cref="JobOutcomes"/>; null before the first run.</summary>
    public string? LastOutcome { get; set; }

    /// <summary>What the last run reported: a short summary, or the error of a failed run.</summary>
    public string? LastMessage { get; set; }

    public int? LastDurationMs { get; set; }

    /// <summary>When a run last ended without an error (with work done or none to do).</summary>
    public DateTime? LastSucceededAt { get; set; }

    /// <summary>Failed runs in a row; back to zero after a run without an error.</summary>
    public int ConsecutiveFailures { get; set; }
}

/// <summary>How a run of a <see cref="ScheduledJob"/> ended.</summary>
public static class JobOutcomes
{
    /// <summary>Did its work.</summary>
    public const string Succeeded = "Succeeded";

    /// <summary>Found nothing to do (e.g. its module is off, or no company uses it).</summary>
    public const string Idle = "Idle";

    /// <summary>Threw; the message holds the error and the job is due again after its interval.</summary>
    public const string Failed = "Failed";

    public static readonly string[] All = [Succeeded, Idle, Failed];
}
