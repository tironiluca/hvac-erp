using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using HvacErp.Application.Jobs;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Telemetry;

namespace HvacErp.Infrastructure.Jobs;

/// <summary>How the background-job runner works (<c>Jobs</c> section; <c>Jobs__…</c> in deployment).</summary>
public sealed class JobRunnerOptions
{
    /// <summary>Configuration section name.</summary>
    public const string Section = "Jobs";

    /// <summary>
    /// Whether this instance runs jobs. Off, it runs none (another instance, or a dedicated worker,
    /// does); the jobs screen still shows them and "run now" still queues a run.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How often an idle runner looks for a due job, in seconds (one indexed query).</summary>
    public int TickSeconds { get; set; } = 2;

    /// <summary>
    /// How long a runner holds a job it started, in minutes. A run that lasts longer may be started a
    /// second time by another instance; a runner that dies leaves the job blocked this long.
    /// </summary>
    public int LeaseMinutes { get; set; } = 15;
}

/// <summary>
/// Runs the registered <see cref="IScheduledJob"/>s: every <see cref="JobRunnerOptions.TickSeconds"/>
/// it claims the longest-due job nobody else holds (<see cref="JobSchedule"/>), runs it in a fresh
/// system-scope context, records the outcome and schedules the next run one interval later; then
/// looks again at once, so a backlog of due jobs drains without waiting for ticks. Safe on several
/// instances. A failing job never stops the runner; each run that did work or failed is measured
/// (<see cref="AppMetrics.RecordJobRun"/>).
/// </summary>
public sealed class JobRunner(
    IEnumerable<IScheduledJob> registered,
    IServiceScopeFactory scopes,
    IOptionsMonitor<JobRunnerOptions> options,
    AppMetrics metrics,
    TimeProvider clock,
    ILogger<JobRunner> logger) : BackgroundService
{
    private readonly Dictionary<string, IScheduledJob> _jobs = registered.ToDictionary(j => j.Name, StringComparer.Ordinal);
    private bool _ensured;

    /// <summary>This runner's name on the rows it holds: host, process and a random suffix.</summary>
    public string Owner { get; } = OwnerName();

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_jobs.Count == 0)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var ran = false;
            if (options.CurrentValue.Enabled)
            {
                try
                {
                    ran = await RunNextAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Job runner could not reach the schedule; retrying on the next tick");
                }
            }

            if (!ran)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(options.CurrentValue.TickSeconds, 1, 60)), clock, stoppingToken);
            }
        }
    }

    /// <summary>
    /// Claims and runs one due job; false when none is due (or every due one is held elsewhere).
    /// The hosted loop calls it; tests call it directly.
    /// </summary>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // The schedule is shared by every tenant and no caller stands behind the runner.
        using var system = db.AsSystem();
        var schedule = new JobSchedule(db);
        var names = _jobs.Keys.ToArray();

        var now = clock.GetUtcNow().UtcDateTime;
        if (!_ensured)
        {
            await schedule.EnsureAsync(names, now, cancellationToken);
            _ensured = true;
        }

        var lease = await schedule.ClaimAsync(
            names, Owner, now, now.AddMinutes(Math.Max(1, options.CurrentValue.LeaseMinutes)), cancellationToken);
        if (lease is null)
        {
            return false;
        }

        var job = _jobs[lease.Name];
        var started = Stopwatch.GetTimestamp();
        string outcome;
        string? message;
        try
        {
            // Its own scope and context: what the job tracks never mixes with the schedule's rows.
            await using var jobScope = scopes.CreateAsyncScope();
            var jobDb = jobScope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var jobSystem = jobDb.AsSystem();
            var result = await job.RunAsync(jobScope.ServiceProvider, cancellationToken);
            (outcome, message) = (result.DidWork ? JobOutcomes.Succeeded : JobOutcomes.Idle, result.Summary);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping: hand the job back still due, so the next runner starts it again at once.
            await schedule.ReleaseAsync(lease, Owner, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            (outcome, message) = (JobOutcomes.Failed, $"{ex.GetType().Name}: {ex.Message}");
            logger.LogWarning(ex, "Background job {Job} failed; due again after its interval", job.Name);
        }

        var duration = Stopwatch.GetElapsedTime(started);
        if (outcome != JobOutcomes.Idle)
        {
            metrics.RecordJobRun(job.Name, outcome == JobOutcomes.Succeeded, duration);
        }

        var finished = clock.GetUtcNow().UtcDateTime;
        // Recorded even while stopping: the run happened.
        if (!await schedule.FinishAsync(lease, Owner, outcome, message, duration, finished, finished + job.Interval, CancellationToken.None))
        {
            logger.LogWarning(
                "Background job {Job} outlived its lease and was taken over by another runner; its outcome was not recorded", job.Name);
        }

        return true;
    }

    private static string OwnerName()
    {
        var name = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        return name.Length <= 200 ? name : name[^200..];
    }
}
