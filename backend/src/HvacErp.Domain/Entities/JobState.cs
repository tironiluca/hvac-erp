namespace HvacErp.Domain.Entities;

/// <summary>
/// Where one background job stands (§20): when it runs next and how its last run ended. One row per
/// job for the whole deployment, whatever the number of API instances; the row is also the lock that
/// keeps two of them from running the job at once.
/// </summary>
public class JobState
{
    /// <summary>The job's name in the code, e.g. <c>erp-export</c>.</summary>
    public required string Name { get; set; }

    /// <summary>UTC; the job runs at the first look after it.</summary>
    public DateTime NextRunAt { get; set; }

    /// <summary>When the last run that ended began; null before the first.</summary>
    public DateTime? LastStartedAt { get; set; }

    public DateTime? LastFinishedAt { get; set; }

    /// <summary>One of <see cref="JobOutcomes"/>; null before the first run.</summary>
    public string? LastOutcome { get; set; }

    /// <summary>Why the last run failed; null when it did not.</summary>
    public string? LastError { get; set; }

    /// <summary>Runs failed in a row; 0 after one that did not fail.</summary>
    public int Failures { get; set; }
}

/// <summary>How a run of a background job ended.</summary>
public static class JobOutcomes
{
    public const string Succeeded = "Succeeded";

    /// <summary>It ran and found nothing to do.</summary>
    public const string Idle = "Idle";

    public const string Failed = "Failed";
}
