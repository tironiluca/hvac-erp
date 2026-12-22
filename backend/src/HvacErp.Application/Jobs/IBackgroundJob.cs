namespace HvacErp.Application.Jobs;

/// <summary>
/// Work the server does on its own, again and again. Registering one (<c>AddScoped&lt;IBackgroundJob, …&gt;</c>)
/// is all it takes: the runner starts it when it is due, on one API instance at a time, retries it
/// sooner after a failure and records how each run ended.
/// </summary>
/// <remarks>
/// A run may be cut short (a deploy, a crash) and then starts over, so it must be safe to repeat. Runs
/// missed while no instance was up are not made up for: the job runs once, late.
/// </remarks>
public interface IBackgroundJob
{
    /// <summary>Its name in the <c>jobs</c> table, in metrics and in the logs; never change it.</summary>
    string Name { get; }

    /// <summary>When to run again after a run that ended at <paramref name="finishedAt"/> (UTC).</summary>
    DateTime NextRunAt(DateTime finishedAt);

    /// <summary>
    /// Does what is due, for every company: the scope's database context works in system mode. Returns
    /// false when it had nothing to look after (its module is off, no company uses it), which is not
    /// measured; throws when it failed.
    /// </summary>
    Task<bool> RunAsync(CancellationToken cancellationToken);
}
