using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Jobs;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Infrastructure.Jobs;

/// <summary>
/// Default <see cref="IJobAdministrationService"/>: the registered jobs joined with their
/// <c>scheduled_jobs</c> rows. A row of a job this release no longer runs is left out.
/// </summary>
public sealed class JobAdministrationService(
    AppDbContext context, IEnumerable<IScheduledJob> registered, TimeProvider clock) : IJobAdministrationService
{
    /// <inheritdoc />
    public async Task<List<JobDto>> GetJobsAsync(CancellationToken cancellationToken = default)
    {
        var jobs = registered.OrderBy(j => j.Name, StringComparer.Ordinal).ToList();
        var names = jobs.Select(j => j.Name).ToList();
        var rows = await context.ScheduledJobs.AsNoTracking()
            .Where(j => names.Contains(j.Name))
            .ToDictionaryAsync(j => j.Name, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        return [.. jobs.Select(j => ToDto(j, rows.GetValueOrDefault(j.Name), now))];
    }

    /// <inheritdoc />
    public async Task<JobDto> RunNowAsync(string name, CancellationToken cancellationToken = default)
    {
        var job = registered.FirstOrDefault(j => j.Name == name)
            ?? throw new NotFoundException("Background job", name);
        var now = clock.GetUtcNow().UtcDateTime;
        var row = await context.ScheduledJobs.FirstOrDefaultAsync(j => j.Name == name, cancellationToken);
        if (row is null)
        {
            // No runner has started since the job was added: the first one finds it due.
            row = new ScheduledJob { Name = name, NextRunAt = now };
            context.ScheduledJobs.Add(row);
        }
        else if (row.NextRunAt > now)
        {
            row.NextRunAt = now;
        }

        await context.SaveChangesAsync(cancellationToken);
        return ToDto(job, row, now);
    }

    private static JobDto ToDto(IScheduledJob job, ScheduledJob? row, DateTime now) => new(
        job.Name,
        (int)Math.Round(job.Interval.TotalSeconds),
        row?.NextRunAt,
        row?.LockedUntil > now,
        row?.LastStartedAt,
        row?.LastFinishedAt,
        row?.LastOutcome,
        row?.LastMessage,
        row?.LastDurationMs,
        row?.LastSucceededAt,
        row?.ConsecutiveFailures ?? 0);
}
