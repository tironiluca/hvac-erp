using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using HvacErp.Application.Jobs;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Configurations;
using HvacErp.Infrastructure.Telemetry;

namespace HvacErp.Infrastructure.Jobs;

/// <summary>
/// Runs every registered <see cref="IBackgroundJob"/> when it is due and records how it ended in the
/// <c>jobs</c> table. Each job has a loop of its own, so a slow one holds up no other.
/// </summary>
/// <remarks>
/// A run holds its job's row with <c>FOR UPDATE SKIP LOCKED</c> from start to end, on a connection of its
/// own: another instance skips the job meanwhile, and if this one dies the lock goes with its
/// connection and the job is due again at once. What the job saves is outside that transaction. The
/// in-memory provider used in tests has neither transactions nor raw SQL: there the claim is a plain read.
/// </remarks>
public sealed class JobRunner(
    IServiceScopeFactory scopes,
    AppMetrics metrics,
    TimeProvider clock,
    ILogger<JobRunner> logger) : BackgroundService
{
    /// <summary>Shortest wait between two looks at a job, also while another instance is running it.</summary>
    internal static readonly TimeSpan MinWait = TimeSpan.FromSeconds(5);

    /// <summary>Longest wait: a row changed by another instance is noticed within it.</summary>
    internal static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    /// <summary>Longest wait before a failed job is tried again; the first are 1, 2, 4… minutes.</summary>
    internal static readonly TimeSpan MaxBackoff = TimeSpan.FromHours(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        List<string> names;
        await using (var scope = scopes.CreateAsyncScope())
        {
            names = scope.ServiceProvider.GetServices<IBackgroundJob>().Select(j => j.Name).ToList();
        }

        await Task.WhenAll(names.Select(name => LoopAsync(name, stoppingToken)));
    }

    private async Task LoopAsync(string name, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = MaxWait;
            try
            {
                wait = await RunIfDueAsync(name, stoppingToken) - Now;
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                // Shutting down: the run is left as it was, due again.
                return;
            }
            catch (Exception ex)
            {
                // The database is away, or the table is not there yet. The job itself never throws this far.
                logger.LogWarning(ex, "Could not claim background job {Job} or record its run; trying again in {Wait}", name, wait);
            }

            await Task.Delay(wait < MinWait ? MinWait : wait > MaxWait ? MaxWait : wait, clock, stoppingToken);
        }
    }

    /// <summary>
    /// Runs the job if it is due and no other instance is at it, and returns when it is due next (a
    /// moment already past when another instance holds it).
    /// </summary>
    internal async Task<DateTime> RunIfDueAsync(string name, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var due = await DueAtAsync(db, name, cancellationToken);
        var now = Now;
        if (due > now)
        {
            return due;
        }

        var relational = db.Database.IsRelational();
        await using var transaction = relational ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        // Not composed with LINQ, so EF sends the statement as written.
        var claimed = relational
            ? db.Jobs.FromSql($"SELECT * FROM jobs WHERE name = {name} AND next_run_at <= {now} FOR UPDATE SKIP LOCKED")
            : db.Jobs.Where(j => j.Name == name && j.NextRunAt <= now);
        if ((await claimed.ToListAsync(cancellationToken)).SingleOrDefault() is not { } state)
        {
            return due;
        }

        await RunAsync(state, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        return state.NextRunAt;
    }

    /// <summary>When the job is due, adding its row (due now) the first time.</summary>
    private async Task<DateTime> DueAtAsync(AppDbContext db, string name, CancellationToken cancellationToken)
    {
        var row = db.Jobs.Where(j => j.Name == name).Select(j => (DateTime?)j.NextRunAt);
        if (await row.SingleOrDefaultAsync(cancellationToken) is { } known)
        {
            return known;
        }

        if (db.Database.IsRelational())
        {
            // Another instance starting at the same moment may add it first: then its row is the one read below.
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO jobs (name, next_run_at, failures) VALUES ({name}, {Now}, 0) ON CONFLICT (name) DO NOTHING", cancellationToken);
        }
        else
        {
            db.Jobs.Add(new JobState { Name = name, NextRunAt = Now });
            await db.SaveChangesAsync(cancellationToken);
        }
        return (await row.SingleAsync(cancellationToken))!.Value;
    }

    /// <summary>Runs the job in a scope of its own and writes the outcome on its claimed row.</summary>
    private async Task RunAsync(JobState state, DateTime startedAt, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        // No caller stands behind a job, and it works for every company.
        using var system = scope.ServiceProvider.GetRequiredService<AppDbContext>().AsSystem();
        var job = scope.ServiceProvider.GetServices<IBackgroundJob>().Single(j => j.Name == state.Name);

        var started = Stopwatch.GetTimestamp();
        string? error = null;
        var worked = false;
        try
        {
            worked = await job.RunAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // A cancelled run is not a failed one: it leaves the row as it was, due again.
            error = ex.GetBaseException().Message;
            logger.LogWarning(ex, "Background job {Job} failed ({Failures} in a row)", job.Name, state.Failures + 1);
        }

        var finishedAt = Now;
        state.LastStartedAt = startedAt;
        state.LastFinishedAt = finishedAt;
        state.LastOutcome = error is not null ? JobOutcomes.Failed : worked ? JobOutcomes.Succeeded : JobOutcomes.Idle;
        state.LastError = error is { Length: > JobStateConfiguration.MaxErrorLength } ? error[..JobStateConfiguration.MaxErrorLength] : error;
        state.Failures = error is null ? 0 : state.Failures + 1;
        state.NextRunAt = job.NextRunAt(finishedAt);
        if (error is not null && finishedAt + Backoff(state.Failures) is var retryAt && retryAt < state.NextRunAt)
        {
            state.NextRunAt = retryAt;
        }

        if (worked || error is not null)
        {
            metrics.RecordJobRun(job.Name, error is null, Stopwatch.GetElapsedTime(started));
        }
    }

    private static TimeSpan Backoff(int failures) =>
        TimeSpan.FromMinutes(Math.Min(MaxBackoff.TotalMinutes, Math.Pow(2, failures - 1)));

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
