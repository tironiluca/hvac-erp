using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using HvacErp.Infrastructure.Erp;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Infrastructure.Telemetry;

/// <summary>
/// Reads the ERP outbox for its gauges every <c>Erp:PollSeconds</c>, only while an exporter observes
/// them. Not a background job of the runner: every API instance reports its own gauges, so each reads
/// for itself.
/// </summary>
public sealed class ErpOutboxMonitor(
    IServiceScopeFactory scopes,
    IOptionsMonitor<ErpOptions> options,
    AppMetrics metrics,
    TimeProvider clock,
    ILogger<ErpOutboxMonitor> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (metrics.OutboxObserved)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    // The outbox holds every tenant's orders and no caller stands behind this.
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    using var system = db.AsSystem();
                    metrics.RecordOutbox(await ErpOutboxSnapshot.ReadAsync(db, clock.GetUtcNow().UtcDateTime, stoppingToken));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Could not read the ERP outbox for its metrics; retrying on the next tick");
                }
            }

            await Task.Delay(options.CurrentValue.PollInterval, clock, stoppingToken);
        }
    }
}
