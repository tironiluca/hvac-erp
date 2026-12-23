using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// The paged client list on a real Postgres: every sort, the search and the filters translate to SQL,
/// the projection copes with a client without a source, and the total counts the caller's company
/// only. Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class ClientListPostgresTests
{
    private const int Clients = 240;
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    private static AppDbContext Open(string database, ITenantContext? tenant = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}")
            .UseSnakeCaseNamingConvention()
            .Options, tenant ?? TestDb.DefaultTenant);

    [Fact]
    public async Task Pages_sorts_searches_and_filters_translate_and_stay_in_the_company()
    {
        if (Server is null) return;

        var database = $"hvac_erp_clients_{Guid.NewGuid():N}";
        await using var db = Open(database);
        try
        {
            await db.Database.MigrateAsync();
            // Every third client came from the shop; every other one lives in Milano. A second company
            // has as many clients again, none of which may show up or be counted.
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO tenants (id, name, is_active, created_at) VALUES (2, 'Other company', true, now());
                INSERT INTO client_sources (tenant_id, description) VALUES (1, 'Shop'), (2, 'Shop');
                INSERT INTO clients (tenant_id, code, full_name, city, phone, source_id)
                SELECT t, 'C' || lpad(n::text, 4, '0'), 'Client ' || lpad(n::text, 4, '0'),
                    CASE WHEN n % 2 = 0 THEN 'Milano' ELSE 'Bergamo' END, '02 ' || n,
                    CASE WHEN n % 3 = 0 THEN (SELECT id FROM client_sources s WHERE s.tenant_id = t) END
                FROM generate_series(1, {Clients}) AS n, (VALUES (1), (2)) AS tenant(t);
                """);
            var shop = await db.ClientSources.Select(s => s.Id).SingleAsync();
            var sut = new ClientService(db, new FakeCurrentUser());

            var first = await sut.ListAsync(new ClientListQuery { Size = 100 });
            var last = await sut.ListAsync(new ClientListQuery { Page = 3, Size = 100 });
            Assert.Equal((Clients, 100, Clients - 200), (first.Total, first.Items.Count, last.Items.Count));
            Assert.Equal("Client 0001", first.Items[0].FullName);
            Assert.Equal("Client 0240", last.Items[^1].FullName);

            foreach (var sort in new[] { "fullName:desc", "code", "city", "source:desc" })
            {
                var page = await sut.ListAsync(new ClientListQuery { Sort = sort, Size = 10 });
                Assert.Equal(10, page.Items.Count);
            }

            // Clients without a source come last both ways (Postgres alone would put them first when descending).
            foreach (var sort in new[] { "source", "source:desc" })
            {
                var bySource = await sut.ListAsync(new ClientListQuery { Sort = sort, Size = Clients / 3 });
                Assert.All(bySource.Items, c => Assert.Equal("Shop", c.SourceDescription));
            }

            var searched = await sut.ListAsync(new ClientListQuery { Search = "CLIENT 001" });
            Assert.Equal(10, searched.Total); // 0010–0019
            Assert.Equal(1, (await sut.ListAsync(new ClientListQuery { Search = "02 240" })).Total);

            var filtered = await sut.ListAsync(new ClientListQuery { SourceId = shop, City = "milano" });
            Assert.Equal(Clients / 6, filtered.Total); // divisible by 2 and 3
            Assert.All(filtered.Items, c => Assert.Equal(("Milano", "Shop"), (c.City, c.SourceDescription)));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
