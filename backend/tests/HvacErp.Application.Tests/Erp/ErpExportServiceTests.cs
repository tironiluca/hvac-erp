using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Erp;
using HvacErp.Application.Pricing;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Erp;
using HvacErp.Infrastructure.Modules;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Erp;

public class ErpExportServiceTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly FakeConnector _connector = new();
    private readonly FakeResolver _resolver;
    private readonly TenantErpConnection _connection;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));
    private readonly RecordingLogger<ErpExportService> _log = new();
    private readonly ErpExportService _erp;
    private readonly QuoteService _quotes;
    private readonly Client _client;
    private readonly Product _external;
    private readonly Dictionary<string, IncentiveScheme> _schemes;

    public ErpExportServiceTests()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        var list = TestDb.AddPriceList(_db);
        _external = TestDb.AddProduct(_db, list, 1000m);
        _client = TestDb.AddClient(_db);
        _schemes = TestDb.SeedIncentiveSchemes(_db);
        _connection = TestDb.AddErpConnection(_db, "Fake");
        _db.SaveChanges();

        _resolver = new FakeResolver(_connector);
        var user = new FakeCurrentUser("sales@example.com");
        _erp = Service(user);
        _quotes = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), user, _erp);
    }

    private async Task<int> CreateQuoteAsync(bool confirm)
    {
        var created = await _quotes.CreateAsync(new UpsertQuoteRequest(
            _client.Id, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Standard22, 0m,
            "Via Roma 1", "Bergamo", "Balcony",
            [new QuoteProductInput(_external.Id, ProductRole.ExternalUnit, 2)], [], [], [],
            Incentives:
            [
                new QuoteIncentiveInput(_schemes[IncentiveSchemeDefaults.AllInclusiveWarranty].Id, AmountModes.Fixed, 100m),
                new QuoteIncentiveInput(_schemes[IncentiveSchemeDefaults.InvoiceDiscount50].Id),
            ]));
        if (confirm)
        {
            await _quotes.ConfirmAsync(created.Id);
        }
        return created.Id;
    }

    private static ConfiguredModuleSwitches Switches(string disabled) =>
        new(new StaticMonitor<ModuleOptions>(new ModuleOptions { Disabled = disabled }));

    [Fact]
    public async Task Confirming_a_quote_queues_nothing_while_the_erp_module_is_switched_off()
    {
        var quotes = new QuoteService(
            _db, new QuoteNumberingService(_db), new QuotePricingService(_db), new FakeCurrentUser("sales@example.com"), _erp,
            modules: Switches("erp"));
        var created = await _quotes.CreateAsync(new UpsertQuoteRequest(
            _client.Id, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Standard22, 0m, null, null, null,
            [new QuoteProductInput(_external.Id, ProductRole.ExternalUnit, 1)], [], [], []));

        await quotes.ConfirmAsync(created.Id);

        Assert.Equal(QuoteStatusCodes.Confirmed, (await _db.Quotes.AsNoTracking().SingleAsync(q => q.Id == created.Id)).CurrentStatus);
        Assert.Empty(await _db.ErpOrderExports.ToListAsync());
    }

    [Fact]
    public async Task Confirming_a_quote_queues_its_order_with_every_priced_line()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);

        var export = await _db.ErpOrderExports.SingleAsync();
        Assert.Equal((quoteId, ErpExportStatuses.Pending, "Fake"), (export.QuoteId, export.Status, export.Connector));

        var order = ErpOrder.FromJson(export.PayloadJson);
        Assert.Equal($"quote-{quoteId}", order.ExternalReference);
        Assert.Equal(_client.FullName, order.Customer.Name);
        Assert.NotNull(order.ConfirmedAt);
        Assert.Equal("Via Roma 1", order.InstallationSite!.Street);
        var product = Assert.Single(order.Lines, l => l.Kind == ErpLineKinds.Product);
        Assert.Equal((2m, 2000m), (product.Quantity, product.Amount));
        var warranty = Assert.Single(order.Lines, l => l.Kind == ErpLineKinds.Incentive);
        Assert.Equal((IncentiveSchemeDefaults.AllInclusiveWarranty, 100m), (warranty.Code, warranty.Amount));
        Assert.NotNull(order.Totals.InvoiceDiscountTotal);
        Assert.Equal(order.Totals.InvoiceDiscountTotal / 2, order.Totals.CustomerPays);
    }

    [Fact]
    public async Task Nothing_is_queued_while_the_integration_is_off()
    {
        Integration(on: false);

        await CreateQuoteAsync(confirm: true);

        Assert.Empty(_db.ErpOrderExports);
    }

    [Fact]
    public async Task A_due_export_is_sent_and_records_the_erp_order_number()
    {
        await CreateQuoteAsync(confirm: true);

        Assert.Equal(1, await _erp.ProcessDueAsync());

        var export = await _db.ErpOrderExports.SingleAsync();
        Assert.Equal((ErpExportStatuses.Sent, "ERP-1", 1), (export.Status, export.ErpOrderNumber, export.Attempts));
        Assert.Equal(0, await _erp.ProcessDueAsync()); // nothing left to send
    }

    [Fact]
    public async Task A_quote_whose_order_is_in_the_erp_can_no_longer_be_deleted()
    {
        var pending = await CreateQuoteAsync(confirm: true);
        await _quotes.DeleteAsync(pending); // queued but never sent: nothing outside knows about it
        Assert.Empty(_db.ErpOrderExports);

        var sent = await CreateQuoteAsync(confirm: true);
        await _erp.ProcessDueAsync();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _quotes.DeleteAsync(sent));
        Assert.Contains("ERP", error.Message);
        Assert.Equal(ErpExportStatuses.Sent, (await _db.ErpOrderExports.SingleAsync()).Status);
    }

    [Fact]
    public async Task A_temporary_failure_is_retried_with_back_off_until_it_succeeds()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.TryLater("503"));
        _connector.Results.Enqueue(ErpPushResult.TryLater("timeout"));

        await _erp.ProcessDueAsync();
        var export = await _db.ErpOrderExports.SingleAsync();
        Assert.Equal((ErpExportStatuses.Pending, 1, "503"), (export.Status, export.Attempts, export.LastError));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddMinutes(1), export.NextAttemptAt);

        Assert.Equal(0, await _erp.ProcessDueAsync()); // not due yet
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _erp.ProcessDueAsync();
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddMinutes(2), export.NextAttemptAt);

        _clock.Advance(TimeSpan.FromMinutes(2));
        await _erp.ProcessDueAsync();
        Assert.Equal((ErpExportStatuses.Sent, 3), (export.Status, export.Attempts));
        Assert.Equal(ErpExportStatuses.Sent, (await _erp.GetAsync(quoteId))!.Status);
    }

    [Fact]
    public async Task A_rejection_fails_at_once_and_retries_stop_after_the_maximum()
    {
        await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.Rejected("400 bad customer"));

        await _erp.ProcessDueAsync();
        var export = await _db.ErpOrderExports.SingleAsync();
        Assert.Equal((ErpExportStatuses.Failed, "400 bad customer"), (export.Status, export.LastError));

        export.Status = ErpExportStatuses.Pending;
        export.Attempts = ErpExportService.MaxAttempts - 1;
        await _db.SaveChangesAsync();
        _connector.Results.Enqueue(ErpPushResult.TryLater("still down"));
        await _erp.ProcessDueAsync();
        Assert.Equal(ErpExportStatuses.Failed, export.Status);
    }

    [Fact]
    public async Task A_connector_exception_counts_as_a_temporary_failure()
    {
        await CreateQuoteAsync(confirm: true);
        _connector.Throw = true;

        await _erp.ProcessDueAsync();

        var export = await _db.ErpOrderExports.SingleAsync();
        Assert.Equal((ErpExportStatuses.Pending, "boom"), (export.Status, export.LastError));
    }

    [Fact]
    public async Task Send_now_needs_a_confirmed_quote_retries_a_failed_export_and_covers_older_quotes()
    {
        var draft = await CreateQuoteAsync(confirm: false);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _erp.SendNowAsync(draft));

        // Confirmed while the integration was off: no export yet; a manual send creates and sends it.
        Integration(on: false);
        var older = await CreateQuoteAsync(confirm: true);
        Integration(on: true);
        Assert.Null(await _erp.GetAsync(older));
        var sent = await _erp.SendNowAsync(older);
        Assert.Equal((ErpExportStatuses.Sent, "ERP-1"), (sent.Status, sent.ErpOrderNumber));
        Assert.Equal(sent, await _erp.SendNowAsync(older)); // already sent: unchanged, no second push

        var failing = await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.Rejected("nope"));
        await _erp.ProcessDueAsync();
        var retried = await _erp.SendNowAsync(failing);
        Assert.Equal((ErpExportStatuses.Sent, 1), (retried.Status, retried.Attempts));
    }

    [Fact]
    public async Task Warehouse_users_cannot_send_to_the_erp()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);
        var asWarehouse = Service(new FakeCurrentUser("stock@example.com", "u2", UserRole.Warehouse));

        await Assert.ThrowsAsync<ForbiddenException>(() => asWarehouse.SendNowAsync(quoteId));
    }

    [Fact]
    public async Task A_failure_is_logged_as_an_error_with_ids_but_not_the_erps_message()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.Rejected("400 customer Mario Rossi has no VAT number"));

        await _erp.ProcessDueAsync();

        var (level, message) = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains($"quote {quoteId}", message);
        Assert.DoesNotContain("Rossi", message);
    }

    [Fact]
    public async Task The_admin_list_shows_every_state_and_a_retry_requeues_only_failed_exports()
    {
        var sent = await CreateQuoteAsync(confirm: true);
        await _erp.ProcessDueAsync();
        var failed = await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.Rejected("400 bad customer"));
        await _erp.ProcessDueAsync();
        var waiting = await CreateQuoteAsync(confirm: true);
        _connector.Results.Enqueue(ErpPushResult.TryLater("503"));
        await _erp.ProcessDueAsync();
        var admin = AsAdmin();

        var all = await admin.GetListAsync(null);
        Assert.Equal((true, 1, 1, 1, false), (all.Enabled, all.Failed, all.Pending, all.Sent, all.Truncated));
        Assert.Equal([waiting, failed, sent], all.Items.Select(i => i.QuoteId)); // most recently queued first
        Assert.All(all.Items, i => Assert.Equal(_client.FullName, i.ClientName));

        var needsAttention = Assert.Single((await admin.GetListAsync(ErpExportStatuses.Failed)).Items);
        Assert.Equal((failed, "400 bad customer", 1), (needsAttention.QuoteId, needsAttention.LastError, needsAttention.Attempts));
        Assert.Equal(1, (await new DashboardService(_db, _clock).GetAsync(null)).ErpExportsFailed);
        // Nobody could act on them while the module is switched off: no alert tile.
        Assert.Equal(0, (await new DashboardService(_db, _clock, Switches("Erp")).GetAsync(null)).ErpExportsFailed);

        // Waiting for more than a day: a filter and a count of its own, on top of the pending ones.
        Assert.Equal((0, 0), ((await admin.GetListAsync("Stalled")).Items.Count, all.Stalled));
        await _db.ErpOrderExports.Where(e => e.QuoteId == waiting).ForEachAsync(e => e.CreatedAt = _clock.GetUtcNow().UtcDateTime.AddHours(-25));
        await _db.SaveChangesAsync();
        var stalled = await admin.GetListAsync("Stalled");
        Assert.Equal((waiting, 1, 1), (Assert.Single(stalled.Items).QuoteId, stalled.Stalled, stalled.Pending));

        // Only the failed one goes back in the queue, from the first attempt and due at once.
        Assert.Equal(1, (await admin.RetryAsync([sent, failed, waiting, 987654])).Requeued);
        var requeued = await _db.ErpOrderExports.AsNoTracking().SingleAsync(e => e.QuoteId == failed);
        Assert.Equal((ErpExportStatuses.Pending, 0, (DateTime?)null, "400 bad customer"),
            (requeued.Status, requeued.Attempts, requeued.NextAttemptAt, requeued.LastError));

        Assert.Equal(1, await _erp.ProcessDueAsync()); // the waiting one is still backing off
        Assert.Equal(ErpExportStatuses.Sent, (await _erp.GetAsync(failed))!.Status);
        Assert.Equal(0, (await admin.GetListAsync(null)).Failed);
    }

    [Fact]
    public async Task The_list_refuses_an_unknown_state_and_a_retry_has_a_size_limit()
    {
        var admin = AsAdmin();

        await Assert.ThrowsAsync<BusinessRuleException>(() => admin.GetListAsync("Lost"));
        await Assert.ThrowsAsync<BusinessRuleException>(
            () => admin.RetryAsync(Enumerable.Range(1, ErpExportService.ListLimit + 1).ToList()));
    }

    [Theory]
    [InlineData(UserRole.Sales)]
    [InlineData(UserRole.Warehouse)]
    public async Task Only_an_admin_reviews_and_retries_exports(UserRole role)
    {
        var service = Service(new FakeCurrentUser("x@example.com", "u4", role));

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetListAsync(null));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.RetryAsync([1]));
    }

    private static readonly TimeSpan Every = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Window = TimeSpan.FromDays(180);

    private static ErpStatusResult Found(string state, string? label = null, string? invoice = null) =>
        ErpStatusResult.Found(new ErpOrderStatus(state, label, invoice));

    [Fact]
    public async Task A_sent_order_is_read_back_on_schedule_until_it_is_invoiced()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);
        Assert.Equal(0, await _erp.RefreshStatusesAsync(Every, Window)); // queued, not in the ERP yet
        await _erp.ProcessDueAsync();

        // Read at once after the push, then not again until a poll interval has passed.
        Assert.Equal(1, await _erp.RefreshStatusesAsync(Every, Window));
        var opened = (await _erp.GetAsync(quoteId))!;
        Assert.Equal((ErpOrderStates.Open, "10 Registered", (string?)null), (opened.ErpState, opened.ErpStateLabel, opened.InvoiceNumber));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, opened.ErpStateChangedAt);
        Assert.Equal(0, await _erp.RefreshStatusesAsync(Every, Window));

        _clock.Advance(Every);
        Assert.Equal(1, await _erp.RefreshStatusesAsync(Every, Window)); // still open: nothing changes
        Assert.Equal(opened.ErpStateChangedAt, (await _erp.GetAsync(quoteId))!.ErpStateChangedAt);

        _clock.Advance(Every);
        _connector.Statuses.Enqueue(Found(ErpOrderStates.Invoiced, "  40 Invoiced ", "FT-2026-000001"));
        await _erp.RefreshStatusesAsync(Every, Window);
        var invoiced = (await _erp.GetAsync(quoteId))!;
        Assert.Equal((ErpOrderStates.Invoiced, "40 Invoiced", "FT-2026-000001"), (invoiced.ErpState, invoiced.ErpStateLabel, invoiced.InvoiceNumber));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, invoiced.ErpStateChangedAt);
        Assert.Equal(["ERP-1", "ERP-1", "ERP-1"], _connector.StatusReads);

        // Final: never asked again. The admin list shows it too.
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, await _erp.RefreshStatusesAsync(Every, Window));
        var row = Assert.Single((await AsAdmin().GetListAsync(null)).Items);
        Assert.Equal((ErpOrderStates.Invoiced, "FT-2026-000001"), (row.ErpState, row.InvoiceNumber));
    }

    [Fact]
    public async Task A_failed_read_ends_the_round_keeps_the_known_state_and_logs_ids_only()
    {
        var first = await CreateQuoteAsync(confirm: true);
        var second = await CreateQuoteAsync(confirm: true);
        await _erp.ProcessDueAsync();
        _log.Entries.Clear();
        _connector.Statuses.Enqueue(ErpStatusResult.Unavailable("ERP answered 500 for customer Mario Rossi"));

        Assert.Equal(1, await _erp.RefreshStatusesAsync(Every, Window));
        var failed = await _db.ErpOrderExports.AsNoTracking().SingleAsync(e => e.QuoteId == first);
        Assert.Equal(((string?)null, _clock.GetUtcNow().UtcDateTime), (failed.ErpState, failed.ErpCheckedAt));
        var (level, message) = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains($"quote {first}", message);
        Assert.DoesNotContain("Rossi", message);

        // The next round goes on with the other order; the failed one waits for the next interval.
        _connector.Statuses.Enqueue(Found(ErpOrderStates.InProgress));
        Assert.Equal(1, await _erp.RefreshStatusesAsync(Every, Window));
        Assert.Equal(ErpOrderStates.InProgress, (await _erp.GetAsync(second))!.ErpState);

        // A state the connector should not have produced counts as a failed read, not a bad row.
        _clock.Advance(Every);
        _connector.Statuses.Enqueue(Found("Shipped"));
        await _erp.RefreshStatusesAsync(Every, Window);
        Assert.Null((await _erp.GetAsync(first))!.ErpState);
    }

    [Fact]
    public async Task Orders_sent_longer_ago_than_the_window_are_no_longer_read()
    {
        await CreateQuoteAsync(confirm: true);
        await _erp.ProcessDueAsync();

        _clock.Advance(Window + TimeSpan.FromMinutes(1));

        Assert.Equal(0, await _erp.RefreshStatusesAsync(Every, Window));
        Assert.Empty(_connector.StatusReads);
    }

    [Fact]
    public async Task Checking_a_quote_by_hand_reads_the_erp_now()
    {
        var draft = await CreateQuoteAsync(confirm: false);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _erp.RefreshStatusAsync(draft)); // no export
        var quoteId = await CreateQuoteAsync(confirm: true);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _erp.RefreshStatusAsync(quoteId)); // queued, not sent
        await _erp.ProcessDueAsync();
        await _erp.RefreshStatusesAsync(Every, Window); // just read: a manual check still asks

        _connector.Statuses.Enqueue(Found(ErpOrderStates.Fulfilled, "30 Delivered"));
        var checkedNow = await _erp.RefreshStatusAsync(quoteId);
        Assert.Equal((ErpOrderStates.Fulfilled, "30 Delivered"), (checkedNow.ErpState, checkedNow.ErpStateLabel));

        _connector.Statuses.Enqueue(ErpStatusResult.Unavailable("ERP answered 404 Not Found"));
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _erp.RefreshStatusAsync(quoteId));
        Assert.Contains("404", error.Message);
        Assert.Equal(ErpOrderStates.Fulfilled, (await _erp.GetAsync(quoteId))!.ErpState);

        var asWarehouse = Service(new FakeCurrentUser("stock@example.com", "u2", UserRole.Warehouse));
        await Assert.ThrowsAsync<ForbiddenException>(() => asWarehouse.RefreshStatusAsync(quoteId));
    }

    private ErpExportService AsAdmin() => Service(new FakeCurrentUser("admin@example.com", "u3", UserRole.Admin));

    private ErpExportService Service(ICurrentUser user) =>
        new(_db, new ErpExportClaims(_db), new ErpConnections(_db, TestSecrets.Protector()), _resolver, user, _clock, _log);

    /// <summary>Switches the company's ERP connection on or off.</summary>
    private void Integration(bool on)
    {
        _connection.Enabled = on;
        _db.SaveChanges();
    }

    [Fact]
    public async Task Orders_go_to_the_companys_own_erp_with_its_decrypted_key()
    {
        _connection.BaseUrl = "https://erp.example.com/api";
        _connection.ApiKeyHeader = "Authorization";
        _connection.ApiKeyProtected = TestSecrets.Protector().Protect("Bearer k1", ErpConnections.ApiKeyPurpose(Tenant.DefaultId));
        await _db.SaveChangesAsync();
        var quoteId = await CreateQuoteAsync(confirm: true);

        await _erp.ProcessDueAsync();
        await _erp.RefreshStatusAsync(quoteId);

        Assert.Equal(2, _connector.Connections.Count);
        Assert.All(_connector.Connections, c => Assert.Equal(
            (Tenant.DefaultId, "https://erp.example.com/api", "Authorization", "Bearer k1"), (c.TenantId, c.BaseUrl, c.ApiKeyHeader, c.ApiKey)));
    }

    [Fact]
    public async Task A_paused_connection_leaves_queued_orders_waiting_without_spending_attempts()
    {
        var quoteId = await CreateQuoteAsync(confirm: true);
        Integration(on: false);

        Assert.Equal(0, await _erp.ProcessDueAsync());
        var waiting = (await _erp.GetAsync(quoteId))!;
        Assert.Equal((ErpExportStatuses.Pending, 0), (waiting.Status, waiting.Attempts));
        Assert.False((await AsAdmin().GetListAsync(null)).Enabled);
        var manual = await Assert.ThrowsAsync<BusinessRuleException>(() => _erp.SendNowAsync(quoteId));
        Assert.Contains("ERP connection", manual.Message);

        Integration(on: true);
        Assert.Equal(1, await _erp.ProcessDueAsync());
        Assert.Equal(ErpExportStatuses.Sent, (await _erp.GetAsync(quoteId))!.Status);
    }

    [Fact]
    public async Task A_key_the_server_cannot_read_keeps_the_order_back_and_says_why()
    {
        _connection.ApiKeyProtected = TestSecrets.Protector("an-older-server-key-of-32-characters").Protect("k", ErpConnections.ApiKeyPurpose(Tenant.DefaultId));
        await _db.SaveChangesAsync();
        var quoteId = await CreateQuoteAsync(confirm: true);

        await _erp.ProcessDueAsync();

        var export = (await _erp.GetAsync(quoteId))!;
        Assert.Equal((ErpExportStatuses.Pending, 1), (export.Status, export.Attempts));
        Assert.Contains("enter it again", export.LastError);
        Assert.Empty(_connector.Connections);
    }

    [Fact]
    public void Back_off_doubles_from_a_minute_and_caps_at_an_hour()
    {
        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60], Enumerable.Range(1, 8).Select(a => ErpExportService.BackOff(a).TotalMinutes));
    }

    private sealed class FakeConnector : IErpConnector
    {
        private int _number;
        public Queue<ErpPushResult> Results { get; } = new();
        public Queue<ErpStatusResult> Statuses { get; } = new();
        public List<string> StatusReads { get; } = [];
        public bool Throw { get; set; }
        public string Name => "Fake";

        public List<ErpConnectionSettings> Connections { get; } = [];

        /// <summary>The next queued answer; an open order when none is queued.</summary>
        public Task<ErpStatusResult> GetOrderStatusAsync(
            ErpConnectionSettings connection, string erpOrderNumber, CancellationToken cancellationToken = default)
        {
            Connections.Add(connection);
            StatusReads.Add(erpOrderNumber);
            return Task.FromResult(Statuses.TryDequeue(out var result)
                ? result
                : ErpStatusResult.Found(new ErpOrderStatus(ErpOrderStates.Open, "10 Registered", null)));
        }

        public Task<ErpPushResult> PushOrderAsync(
            ErpConnectionSettings connection, ErpOrder order, CancellationToken cancellationToken = default)
        {
            Connections.Add(connection);
            if (Throw)
            {
                throw new HttpRequestException("boom");
            }
            return Task.FromResult(Results.TryDequeue(out var result) ? result : ErpPushResult.Accepted($"ERP-{++_number}"));
        }
    }

    private sealed class FakeResolver(IErpConnector connector) : IErpConnectorResolver
    {
        public IErpConnector? ByName(string name) => name == connector.Name ? connector : null;
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
