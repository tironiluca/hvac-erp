namespace HvacErp.Application.Jobs;

/// <summary>
/// A background job run by the job runner every <see cref="Interval"/>, on one API instance at a time
/// however many there are. Register it as a singleton <see cref="IScheduledJob"/> (the runner and the
/// jobs screen find it there). Each run gets a fresh scope whose database context works in the
/// system scope — a job has no caller, so it sees every tenant and must name the tenant of every row
/// it writes. A run that throws is recorded as failed and the job is due again after its interval.
/// </summary>
public interface IScheduledJob
{
    /// <summary>Stable name, the key of its <c>scheduled_jobs</c> row and the <c>job</c> tag of its metrics (kebab-case).</summary>
    string Name { get; }

    /// <summary>The time from the end of one run to the next one; read again after every run.</summary>
    TimeSpan Interval { get; }

    /// <summary>Runs the job once with <paramref name="services"/>, the run's own scope.</summary>
    Task<JobRunResult> RunAsync(IServiceProvider services, CancellationToken cancellationToken);
}

/// <summary>What a run of an <see cref="IScheduledJob"/> did.</summary>
/// <param name="DidWork">False when there was nothing to do: recorded as idle and not measured.</param>
/// <param name="Summary">A short line for the jobs screen (counts, never personal data).</param>
public sealed record JobRunResult(bool DidWork, string? Summary = null)
{
    /// <summary>Nothing to do this time.</summary>
    public static JobRunResult Idle(string? summary = null) => new(false, summary);

    /// <summary>Did some work, summed up by <paramref name="summary"/>.</summary>
    public static JobRunResult Worked(string? summary = null) => new(true, summary);
}
