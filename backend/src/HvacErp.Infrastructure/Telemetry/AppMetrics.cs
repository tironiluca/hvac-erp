using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Infrastructure.Telemetry;

/// <summary>Where the ERP outbox stands, across every tenant.</summary>
/// <param name="Pending">Exports waiting to be sent (including those backing off after a failure).</param>
/// <param name="Failed">Exports that gave up and wait for an Admin's retry.</param>
/// <param name="OldestPendingAge">How long the oldest pending export has waited; zero when none waits.</param>
public sealed record ErpOutboxSnapshot(long Pending, long Failed, TimeSpan OldestPendingAge)
{
    /// <summary>Reads the snapshot; the context must be in system mode (the outbox spans tenants).</summary>
    public static async Task<ErpOutboxSnapshot> ReadAsync(AppDbContext db, DateTime utcNow, CancellationToken cancellationToken)
    {
        var rows = await db.ErpOrderExports
            .Where(e => e.Status == ErpExportStatuses.Pending || e.Status == ErpExportStatuses.Failed)
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.LongCount(), Oldest = g.Min(e => e.CreatedAt) })
            .ToListAsync(cancellationToken);

        var pending = rows.FirstOrDefault(r => r.Status == ErpExportStatuses.Pending);
        var failed = rows.FirstOrDefault(r => r.Status == ErpExportStatuses.Failed);
        var age = pending is null ? TimeSpan.Zero : utcNow - pending.Oldest;
        return new ErpOutboxSnapshot(pending?.Count ?? 0, failed?.Count ?? 0, age < TimeSpan.Zero ? TimeSpan.Zero : age);
    }
}

/// <summary>
/// The application's own metrics (meter <see cref="MeterName"/>): background job outcomes and the
/// ERP outbox. Exported over OTLP when telemetry is configured; free otherwise — nothing is measured
/// while no listener is attached, and the outbox is only queried while someone reads it.
/// </summary>
public sealed class AppMetrics
{
    /// <summary>Meter name to subscribe to.</summary>
    public const string MeterName = "HvacErp";

    /// <summary>The ERP export job, as the <c>job</c> tag of the job instruments.</summary>
    public const string ErpExportJob = "erp-export";

    private readonly Counter<long> _jobRuns;
    private readonly Histogram<double> _jobDuration;
    private readonly ObservableGauge<long> _outboxPending;
    private ErpOutboxSnapshot? _outbox;

    /// <summary>Creates the instruments on <paramref name="meters"/>.</summary>
    public AppMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _jobRuns = meter.CreateCounter<long>(
            "hvac.jobs.runs", unit: "{run}", description: "Background job runs, by job and outcome (success / failure).");
        _jobDuration = meter.CreateHistogram<double>(
            "hvac.jobs.duration", unit: "s", description: "How long a background job run took.");
        _outboxPending = meter.CreateObservableGauge(
            "hvac.erp.outbox.pending", () => Outbox?.Pending ?? 0, unit: "{export}",
            description: "ERP exports waiting to be sent, including those backing off after a failure.");
        meter.CreateObservableGauge(
            "hvac.erp.outbox.failed", () => Outbox?.Failed ?? 0, unit: "{export}",
            description: "ERP exports that gave up and wait for an Admin's retry. Alert when above zero.");
        meter.CreateObservableGauge(
            "hvac.erp.outbox.oldest_pending_age", () => (Outbox?.OldestPendingAge ?? TimeSpan.Zero).TotalSeconds, unit: "s",
            description: "How long the oldest pending ERP export has waited. Alert when it keeps growing.");
    }

    /// <summary>Whether an exporter reads the outbox gauges, i.e. whether a snapshot is worth a query.</summary>
    public bool OutboxObserved => _outboxPending.Enabled;

    /// <summary>The last snapshot recorded, if any.</summary>
    public ErpOutboxSnapshot? Outbox => Volatile.Read(ref _outbox);

    /// <summary>Records the outbox as last read.</summary>
    public void RecordOutbox(ErpOutboxSnapshot snapshot) => Volatile.Write(ref _outbox, snapshot);

    /// <summary>Records one run of <paramref name="job"/>.</summary>
    public void RecordJobRun(string job, bool success, TimeSpan duration)
    {
        var tags = new TagList { { "job", job }, { "outcome", success ? "success" : "failure" } };
        _jobRuns.Add(1, tags);
        _jobDuration.Record(duration.TotalSeconds, tags);
    }
}
