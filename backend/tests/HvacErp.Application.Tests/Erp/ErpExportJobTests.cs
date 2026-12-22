using Microsoft.Extensions.Logging.Abstractions;
using HvacErp.Application.Common;
using HvacErp.Application.Erp;
using HvacErp.Application.Modules;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Erp;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Erp;

/// <summary>When the ERP export job has something to look after, and how often it runs.</summary>
public class ErpExportJobTests
{
    private readonly AppDbContext _db = TestDb.Create(TestDb.DefaultTenant);

    private ErpExportJob Job(int pollSeconds = 30, params string[] disabled) =>
        new(new ErpConnections(_db, TestSecrets.Protector()),
            new ErpExportService(_db, new ErpExportClaims(_db), new ErpConnections(_db, TestSecrets.Protector()),
                new ErpConnectorResolver([]), new FakeCurrentUser(), TimeProvider.System, NullLogger<ErpExportService>.Instance),
            new Switches(disabled), new StaticMonitor<ErpOptions>(new ErpOptions { PollSeconds = pollSeconds }), NullLogger<ErpExportJob>.Instance);

    private async Task ConnectAsync(bool enabled)
    {
        _db.TenantErpConnections.Add(new TenantErpConnection { Provider = "Http", Enabled = enabled, BaseUrl = "https://erp.example.com" });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task It_is_idle_until_a_company_switches_its_connection_on()
    {
        Assert.False(await Job().RunAsync(default));
        await ConnectAsync(enabled: true);
        Assert.True(await Job().RunAsync(default));
    }

    [Fact]
    public async Task It_is_idle_while_connections_are_paused_or_the_module_is_off()
    {
        await ConnectAsync(enabled: false);
        Assert.False(await Job().RunAsync(default));

        _db.TenantErpConnections.Single().Enabled = true;
        await _db.SaveChangesAsync();
        Assert.False(await Job(disabled: AppModules.Erp).RunAsync(default));
    }

    [Theory]
    [InlineData(30, 30)]
    [InlineData(0, 5)]
    public void It_runs_every_poll_interval_never_below_five_seconds(int configured, int expected)
    {
        var finished = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        Assert.Equal(finished.AddSeconds(expected), Job(configured).NextRunAt(finished));
    }

    private sealed class Switches(string[] disabled) : IModuleSwitches
    {
        public bool IsEnabled(string module) => !disabled.Contains(module);
        public IReadOnlyList<string> Enabled => [.. AppModules.All.Except(disabled)];
    }
}
