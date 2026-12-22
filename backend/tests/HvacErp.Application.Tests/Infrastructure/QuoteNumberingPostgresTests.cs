using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Pricing;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// Quote numbering with several people creating quotes at once, on a real Postgres (the in-memory
/// provider has no locks and no concurrent statements): numbering reads the store's series and the
/// insert claims it, so without the store's lock two requests read the same "next" number and one of
/// them fails on the unique index. Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class QuoteNumberingPostgresTests
{
    private const int Concurrent = 8;
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    private static AppDbContext Open(string database) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}")
            .UseSnakeCaseNamingConvention()
            .Options, TestDb.DefaultTenant);

    [Fact]
    public async Task First_quotes_created_at_once_for_different_clients_get_consecutive_numbers()
    {
        if (Server is null) return;

        var database = await CreateDatabaseAsync(clients: Concurrent);
        try
        {
            var (clientIds, productId) = await ClientsAndUnitAsync(database);

            var created = await AllAtOnceAsync(clientIds.Select(clientId => (clientId, productId)), database);

            Assert.Equal(Enumerable.Range(1, Concurrent), created.Select(q => q.Number).Order());
            Assert.All(created, q => Assert.Equal((1, 0), (q.Version, q.Revision)));
        }
        finally
        {
            await DropAsync(database);
        }
    }

    [Fact]
    public async Task Quotes_created_at_once_for_one_client_and_unit_share_the_number_and_get_successive_revisions()
    {
        if (Server is null) return;

        var database = await CreateDatabaseAsync(clients: 1);
        try
        {
            var (clientIds, productId) = await ClientsAndUnitAsync(database);

            var created = await AllAtOnceAsync(Enumerable.Repeat((clientIds[0], productId), Concurrent), database);

            Assert.Single(created.Select(q => (q.Number, q.Version)).Distinct());
            Assert.Equal(Enumerable.Range(0, Concurrent), created.Select(q => q.Revision).Order());
        }
        finally
        {
            await DropAsync(database);
        }
    }

    [Fact]
    public async Task Revisions_versions_and_duplicates_made_at_once_never_collide()
    {
        if (Server is null) return;

        var database = await CreateDatabaseAsync(clients: 1);
        try
        {
            var (clientIds, productId) = await ClientsAndUnitAsync(database);
            var source = Assert.Single(await AllAtOnceAsync([(clientIds[0], productId)], database));

            var copies = await AllAtOnceAsync(
                Enumerable.Range(0, Concurrent * 3).Select<int, Func<QuoteService, Task<QuoteDetailDto>>>(i => (i % 3) switch
                {
                    0 => service => service.CreateRevisionAsync(source.Id),
                    1 => service => service.CreateVersionAsync(source.Id),
                    _ => service => service.DuplicateAsync(source.Id, new DuplicateQuoteRequest()),
                }), database);

            Assert.Equal(Enumerable.Range(1, Concurrent), copies.Where((_, i) => i % 3 == 0).Select(q => q.Revision).Order());
            Assert.Equal(Enumerable.Range(2, Concurrent), copies.Where((_, i) => i % 3 == 1).Select(q => q.Version).Order());
            Assert.Equal(Enumerable.Range(source.Number + 1, Concurrent), copies.Where((_, i) => i % 3 == 2).Select(q => q.Number).Order());
        }
        finally
        {
            await DropAsync(database);
        }
    }

    private static Task<QuoteDetailDto[]> AllAtOnceAsync(IEnumerable<(int ClientId, int ProductId)> requests, string database) =>
        AllAtOnceAsync(
            requests.Select<(int ClientId, int ProductId), Func<QuoteService, Task<QuoteDetailDto>>>(
                request => service => service.CreateAsync(Request(request.ClientId, request.ProductId))), database);

    /// <summary>
    /// Creates one quote per request, each through its own context (its own connection, as separate
    /// API requests would), all released together.
    /// </summary>
    private static async Task<QuoteDetailDto[]> AllAtOnceAsync(IEnumerable<Func<QuoteService, Task<QuoteDetailDto>>> requests, string database)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = requests.Select(async request =>
        {
            await using var db = Open(database);
            await db.Database.OpenConnectionAsync(); // connected before the start, so all race from the gate
            var service = new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), new FakeCurrentUser("sales@example.com"));
            await start.Task;
            return await request(service);
        }).ToList();

        start.SetResult();
        return await Task.WhenAll(running);
    }

    private static UpsertQuoteRequest Request(int clientId, int productId) => new(
        ClientId: clientId,
        OperatorId: null,
        ParentQuoteId: null,
        Department: QuoteDepartmentCodes.Store,
        Predisposed: true,
        Vat: VatCodes.Exempt,
        ManualDiscount: 0m,
        InstallationAddress: null,
        InstallationCity: null,
        InstallationPositionNotes: null,
        Products: [new QuoteProductInput(productId, ProductRole.ExternalUnit, 1)],
        DuctedUnits: [],
        ServiceItems: [],
        Extras: [],
        Incentives: []);

    private static async Task<(List<int> ClientIds, int ProductId)> ClientsAndUnitAsync(string database)
    {
        await using var db = Open(database);
        var clientIds = await db.Clients.OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();
        var productId = await db.Products.OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
        return (clientIds, productId);
    }

    private static async Task<string> CreateDatabaseAsync(int clients)
    {
        var database = $"hvac_erp_numbering_{Guid.NewGuid():N}";
        await using var db = Open(database);
        await db.Database.MigrateAsync();
        await DevDataSeeder.SeedAsync(db);
        for (var i = 1; i <= clients; i++)
        {
            db.Clients.Add(new Client { Code = $"N{i:000}", FullName = $"Numbering client {i}" });
        }
        await db.SaveChangesAsync();
        return database;
    }

    private static async Task DropAsync(string database)
    {
        await using var db = Open(database);
        await db.Database.EnsureDeletedAsync();
    }
}
