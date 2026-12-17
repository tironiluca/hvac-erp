namespace HvacErp.Application.Jobs;

/// <summary>One background job as a platform administrator sees it.</summary>
/// <param name="Name">The job's stable name (the SPA translates it, falling back to the name).</param>
/// <param name="IntervalSeconds">Time between the end of a run and the next one.</param>
/// <param name="NextRunAt">When it is next due; null until a runner has scheduled it.</param>
/// <param name="Running">Whether a runner holds it right now.</param>
/// <param name="LastOutcome">One of <c>JobOutcomes</c>; null before the first run.</param>
/// <param name="LastMessage">The last run's summary, or its error.</param>
/// <param name="ConsecutiveFailures">Failed runs in a row.</param>
public sealed record JobDto(
    string Name,
    int IntervalSeconds,
    DateTime? NextRunAt,
    bool Running,
    DateTime? LastStartedAt,
    DateTime? LastFinishedAt,
    string? LastOutcome,
    string? LastMessage,
    int? LastDurationMs,
    DateTime? LastSucceededAt,
    int ConsecutiveFailures);

/// <summary>The background jobs of the deployment, for platform administrators.</summary>
public interface IJobAdministrationService
{
    /// <summary>Every job this release runs, by name, with its schedule and last outcome.</summary>
    Task<List<JobDto>> GetJobsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes <paramref name="name"/> due now: a runner starts it within a tick, or right after the run
    /// in progress. 404 for a name this release does not run.
    /// </summary>
    Task<JobDto> RunNowAsync(string name, CancellationToken cancellationToken = default);
}
