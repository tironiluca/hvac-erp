using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using HvacErp.Application.Erp;
using HvacErp.Application.Jobs;
using HvacErp.Application.Modules;
using HvacErp.Infrastructure.Telemetry;

namespace HvacErp.Infrastructure.Erp;

/// <summary>
/// Sends due ERP exports every <c>Erp:PollSeconds</c>, each through its own company's connection,
/// then reads back the status of sent orders that are due for it (every <c>Erp:StatusPollMinutes</c>
/// per order). Idle (one cheap check) while no company has a connection switched on. An order the ERP
/// refuses is recorded on its export row and does not fail the job.
/// </summary>
public sealed class ErpExportJob(
    IErpConnections connections,
    IErpExportService exports,
    IModuleSwitches modules,
    IOptionsMonitor<ErpOptions> options,
    ILogger<ErpExportJob> logger) : IBackgroundJob
{
    /// <inheritdoc />
    public string Name => AppMetrics.ErpExportJob;

    /// <inheritdoc />
    public DateTime NextRunAt(DateTime finishedAt) => finishedAt + options.CurrentValue.PollInterval;

    /// <inheritdoc />
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        // A switched-off module sends nothing; its queue waits for the module to come back.
        if (!modules.IsEnabled(AppModules.Erp) || !await connections.AnyEnabledAsync(cancellationToken))
        {
            return false;
        }

        var sent = await exports.ProcessDueAsync(cancellationToken: cancellationToken);
        if (sent > 0)
        {
            logger.LogInformation("Processed {Count} ERP order export(s)", sent);
        }

        var settings = options.CurrentValue;
        if (settings.StatusPollMinutes > 0)
        {
            await exports.RefreshStatusesAsync(
                TimeSpan.FromMinutes(settings.StatusPollMinutes),
                TimeSpan.FromDays(Math.Max(1, settings.StatusPollDays)),
                cancellationToken: cancellationToken);
        }
        return true;
    }
}
