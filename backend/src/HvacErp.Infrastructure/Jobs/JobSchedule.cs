using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Infrastructure.Jobs;

/// <summary>A job a runner holds until <see cref="ScheduledJob.LockedUntil"/>.</summary>
/// <param name="Name">The job.</param>
/// <param name="Due">Its <see cref="ScheduledJob.NextRunAt"/> when it was claimed: a different value at the end means "run now" was asked meanwhile.</param>
public sealed record JobLease(string Name, DateTime Due);

/// <summary>
/// The <c>scheduled_jobs</c> rows as the job runner uses them. A claim is one statement — pick the
/// longest-due job nobody holds with <c>FOR UPDATE SKIP LOCKED</c> and stamp a lease on it — so two
/// instances never take the same job, and no transaction stays open while it runs. A runner that dies
/// mid-run leaves its lease to expire (<c>Jobs:LeaseMinutes</c>); then any runner takes the job again.
/// </summary>
/// <remarks>
/// The in-memory provider used in tests has neither raw SQL nor row locks: there the same steps are
/// plain reads and writes (one runner per test process).
/// </remarks>
public sealed class JobSchedule(AppDbContext context)
{
    /// <summary>Longest message kept from a run (an error is cut to it).</summary>
    public const int MaxMessageLength = 1000;

    /// <summary>Adds a row, due at <paramref name="now"/>, for each of <paramref name="names"/> that has none.</summary>
    public async Task EnsureAsync(IReadOnlyCollection<string> names, DateTime now, CancellationToken cancellationToken)
    {
        if (context.Database.IsRelational())
        {
            var list = names.ToArray();
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO scheduled_jobs (name, next_run_at, consecutive_failures)
                SELECT n, {now}, 0 FROM unnest({list}) AS n
                ON CONFLICT (name) DO NOTHING
                """,
                cancellationToken);
            return;
        }

        var known = await context.ScheduledJobs.Where(j => names.Contains(j.Name)).Select(j => j.Name).ToListAsync(cancellationToken);
        context.ScheduledJobs.AddRange(names.Except(known).Select(n => new ScheduledJob { Name = n, NextRunAt = now }));
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Claims the longest-due of <paramref name="names"/> that no runner holds (or whose lease ran out)
    /// for <paramref name="owner"/> until <paramref name="leaseUntil"/>, or returns null. Never waits.
    /// </summary>
    public async Task<JobLease?> ClaimAsync(
        IReadOnlyCollection<string> names, string owner, DateTime now, DateTime leaseUntil, CancellationToken cancellationToken)
    {
        if (context.Database.IsRelational())
        {
            var list = names.ToArray();
            var claimed = await context.Database.SqlQuery<ClaimedRow>(
                $"""
                UPDATE scheduled_jobs SET locked_by = {owner}, locked_until = {leaseUntil}, last_started_at = {now}
                WHERE name = (
                    SELECT name FROM scheduled_jobs
                    WHERE name = ANY({list}) AND next_run_at <= {now} AND (locked_until IS NULL OR locked_until < {now})
                    ORDER BY next_run_at, name
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING name AS "Name", next_run_at AS "Due"
                """).ToListAsync(cancellationToken);
            return claimed.Count == 0 ? null : new JobLease(claimed[0].Name, claimed[0].Due);
        }

        var job = await context.ScheduledJobs
            .Where(j => names.Contains(j.Name) && j.NextRunAt <= now && (j.LockedUntil == null || j.LockedUntil < now))
            .OrderBy(j => j.NextRunAt).ThenBy(j => j.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return null;
        }

        (job.LockedBy, job.LockedUntil, job.LastStartedAt) = (owner, leaseUntil, now);
        await context.SaveChangesAsync(cancellationToken);
        return new JobLease(job.Name, job.NextRunAt);
    }

    /// <summary>
    /// Records how the run ended and releases the job, due again at <paramref name="nextRunAt"/> unless
    /// "run now" was asked during the run. False when <paramref name="owner"/> no longer held it (its
    /// lease ran out and another runner took the job): then nothing is written.
    /// </summary>
    public async Task<bool> FinishAsync(
        JobLease lease, string owner, string outcome, string? message, TimeSpan duration, DateTime finishedAt, DateTime nextRunAt,
        CancellationToken cancellationToken)
    {
        message = Cut(message);
        var durationMs = (int)Math.Min(int.MaxValue, Math.Round(duration.TotalMilliseconds));
        var failed = outcome == JobOutcomes.Failed;

        if (context.Database.IsRelational())
        {
            var updated = await context.Database.ExecuteSqlAsync(
                $"""
                UPDATE scheduled_jobs SET
                    locked_by = NULL, locked_until = NULL,
                    last_finished_at = {finishedAt}, last_outcome = {outcome}, last_message = {message},
                    last_duration_ms = {durationMs},
                    last_succeeded_at = CASE WHEN {failed} THEN last_succeeded_at ELSE {finishedAt} END,
                    consecutive_failures = CASE WHEN {failed} THEN consecutive_failures + 1 ELSE 0 END,
                    next_run_at = CASE WHEN next_run_at = {lease.Due} THEN {nextRunAt} ELSE next_run_at END
                WHERE name = {lease.Name} AND locked_by = {owner}
                """,
                cancellationToken);
            return updated == 1;
        }

        var job = await context.ScheduledJobs.FirstOrDefaultAsync(j => j.Name == lease.Name && j.LockedBy == owner, cancellationToken);
        if (job is null)
        {
            return false;
        }

        await context.Entry(job).ReloadAsync(cancellationToken);
        (job.LockedBy, job.LockedUntil) = (null, null);
        (job.LastFinishedAt, job.LastOutcome, job.LastMessage, job.LastDurationMs) = (finishedAt, outcome, message, durationMs);
        job.LastSucceededAt = failed ? job.LastSucceededAt : finishedAt;
        job.ConsecutiveFailures = failed ? job.ConsecutiveFailures + 1 : 0;
        job.NextRunAt = job.NextRunAt == lease.Due ? nextRunAt : job.NextRunAt;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Gives the job back without recording a run (the runner is stopping mid-run): it stays due, so
    /// the next runner starts it again at once.
    /// </summary>
    public async Task ReleaseAsync(JobLease lease, string owner, CancellationToken cancellationToken)
    {
        if (context.Database.IsRelational())
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                UPDATE scheduled_jobs SET locked_by = NULL, locked_until = NULL
                WHERE name = {lease.Name} AND locked_by = {owner}
                """,
                cancellationToken);
            return;
        }

        var job = await context.ScheduledJobs.FirstOrDefaultAsync(j => j.Name == lease.Name && j.LockedBy == owner, cancellationToken);
        if (job is not null)
        {
            (job.LockedBy, job.LockedUntil) = (null, null);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private static string? Cut(string? message) =>
        message is { Length: > MaxMessageLength } ? message[..(MaxMessageLength - 1)] + "…" : message;

    // A class with setters: what EF materialises from a raw query of an unmapped type.
    private sealed class ClaimedRow
    {
        public string Name { get; set; } = string.Empty;

        public DateTime Due { get; set; }
    }
}
