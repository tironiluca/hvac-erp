using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Jobs;

/// <summary>A background job and how its last run ended.</summary>
/// <param name="Name">Its name in the code, e.g. <c>erp-export</c>.</param>
/// <param name="LastStartedAt">When the last run that ended began (UTC); null before the first.</param>
/// <param name="LastFinishedAt">When it ended.</param>
/// <param name="LastOutcome"><c>Succeeded</c>, <c>Idle</c> (nothing to do) or <c>Failed</c>; null before the first run.</param>
/// <param name="LastError">Why it failed; null when it did not.</param>
/// <param name="Failures">Runs failed in a row.</param>
/// <param name="NextRunAt">When it is due again (UTC); null until the runner has met it.</param>
public sealed record JobStatusDto(
    string Name,
    DateTime? LastStartedAt,
    DateTime? LastFinishedAt,
    string? LastOutcome,
    string? LastError,
    int Failures,
    DateTime? NextRunAt);

/// <summary>What the background jobs of the deployment have been doing.</summary>
public interface IJobStatusService
{
    /// <summary>Every job of this release, by name. A row left by a job that no longer exists is not listed.</summary>
    Task<List<JobStatusDto>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>Default <see cref="IJobStatusService"/>.</summary>
public class JobStatusService(IAppDbContext context, IEnumerable<IBackgroundJob> jobs) : IJobStatusService
{
    /// <inheritdoc />
    public async Task<List<JobStatusDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var states = await context.Jobs.AsNoTracking().ToDictionaryAsync(j => j.Name, cancellationToken);
        return jobs.Select(j => j.Name).Order(StringComparer.Ordinal)
            .Select(name => states.GetValueOrDefault(name) is { } s
                ? new JobStatusDto(name, s.LastStartedAt, s.LastFinishedAt, s.LastOutcome, s.LastError, s.Failures, s.NextRunAt)
                : new JobStatusDto(name, null, null, null, null, 0, null))
            .ToList();
    }
}
