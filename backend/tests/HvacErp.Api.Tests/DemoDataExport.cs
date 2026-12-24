using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Health;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Api.Tests;

/// <summary>
/// Writes the data of the try-it demo (<c>frontend/demo/data.json</c>, read by
/// <c>frontend/src/app/demo/</c>): the API's own answers over its demo seed, so the demo's
/// in-browser API returns what the real one would. Not a test: it runs only when
/// <c>DEMO_DATA_OUT</c> names the file to write and <c>POSTGRES_TEST_CONNECTION</c> a server whose
/// user may create databases (a scratch database is created and dropped).
/// <code>
/// DEMO_DATA_OUT=$PWD/../frontend/demo/data.json \
/// POSTGRES_TEST_CONNECTION="Host=localhost;Username=postgres;Password=postgres" \
///   dotnet test --filter DemoDataExport
/// </code>
/// Everything in it comes from <c>DevDataSeeder</c> and <c>DemoDataSeeder</c>: invented names, no
/// customer data.
/// </summary>
public class DemoDataExport
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly string? Output = Environment.GetEnvironmentVariable("DEMO_DATA_OUT");

    [Fact]
    public async Task Export_the_demo_data()
    {
        if (Server is null || Output is null) return;

        var database = $"{Server};Database=hvac_erp_demo_{Guid.NewGuid():N}";
        await using var factory = new PostgresApiFactory(database);
        var options = factory.Services.GetRequiredService<DbContextOptions<AppDbContext>>();
        try
        {
            await using (var system = new AppDbContext(options, FixedTenantContext.System))
            {
                await system.Database.MigrateAsync();
            }
            await using (var seed = await SeedContext.CreateAsync(factory.Services))
            {
                await DevDataSeeder.SeedAsync(seed);
                await DemoDataSeeder.SeedAsync(seed);
            }

            int tenantId, storeId;
            await using (var system = new AppDbContext(options, FixedTenantContext.System))
            {
                tenantId = await system.Tenants.OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();
                storeId = await system.Stores.Where(s => s.TenantId == tenantId).OrderBy(s => s.Id).Select(s => s.Id).FirstAsync();
            }

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Add(ApiFactory.RoleHeader, "Admin");
            client.DefaultRequestHeaders.Add(ApiFactory.TenantHeader, tenantId.ToString());
            client.DefaultRequestHeaders.Add(ApiFactory.StoresHeader, storeId.ToString());
            client.DefaultRequestHeaders.Add(ApiFactory.PlatformAdminHeader, "true");

            async Task<JsonNode?> Get(string path)
            {
                var response = await client.GetAsync(path);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path}: {(int)response.StatusCode}");
                return JsonNode.Parse(await response.Content.ReadAsStringAsync());
            }

            async Task<JsonArray> All(string path)
            {
                var all = new JsonArray();
                for (var page = 1; ; page++)
                {
                    var separator = path.Contains('?') ? '&' : '?';
                    var result = (await Get($"{path}{separator}page={page}&size=100"))!;
                    var items = result["items"]!.AsArray();
                    foreach (var item in items.ToList())
                    {
                        all.Add(item!.DeepClone());
                    }
                    if (items.Count < 100) return all;
                }
            }

            async Task<JsonArray> Each(JsonArray rows, Func<JsonNode, string> path)
            {
                var details = new JsonArray();
                foreach (var row in rows)
                {
                    details.Add(await Get(path(row!)));
                }
                return details;
            }

            // Answers that do not change in the demo, by path (and query).
            var responses = new JsonObject();
            async Task Keep(string path) => responses[path] = await Get(path);

            foreach (var lookup in new[]
            {
                "client-sources", "installers", "operators", "product-types", "service-items", "extra-types",
                "incentive-schemes", "product-price-lists", "vat-options", "repair-statuses", "quote-statuses",
                "duct-system-types", "quote-departments", "day-slots", "refrigerants", "fgas-record-types",
            })
            {
                await Keep($"/api/lookups/{lookup}");
            }
            await Keep("/api/branding/current");
            await Keep("/api/admin/branding");
            await Keep("/api/admin/company");
            await Keep("/api/admin/stores");
            await Keep("/api/admin/members");
            await Keep("/api/admin/erp-connection");
            await Keep("/api/admin/installation-times");
            await Keep("/api/admin/attention-limits");
            await Keep("/api/admin/unit-matrices");
            foreach (var matrix in responses["/api/admin/unit-matrices"]!.AsArray())
            {
                await Keep($"/api/lookups/products/{matrix!["productId"]}/matrix");
            }
            await Keep("/api/platform/tenants");
            await Keep("/api/platform/lookups");
            foreach (var kind in responses["/api/platform/lookups"]!.AsArray())
            {
                var code = kind is JsonObject o ? (o["kind"] ?? o["code"])!.GetValue<string>() : kind!.GetValue<string>();
                await Keep($"/api/platform/lookups/{code}");
            }
            await Keep("/api/pdf-templates");
            foreach (var template in responses["/api/pdf-templates"]!.AsArray())
            {
                await Keep($"/api/pdf-templates/{template!["id"]}");
            }
            foreach (var type in new[] { "Quote", "Repair", "Installation" })
            {
                await Keep($"/api/pdf-templates/catalog?documentType={type}");
            }

            // The catalogue: every unit, active or not, through the picker's lookup by id.
            var products = new JsonArray();
            var priceListIds = new HashSet<int>();
            foreach (var category in new[] { "Outdoor", "Indoor" })
            {
                foreach (var product in (await Get($"/api/lookups/products?category={category}&limit=200"))!.AsArray())
                {
                    products.Add(product!.DeepClone());
                }
            }

            var clients = await All("/api/clients");
            var quotes = await Each(await All("/api/quotes"), q => $"/api/quotes/{q["id"]}");
            var repairs = await Each(await All("/api/repairs"), r => $"/api/repairs/{r["id"]}");
            var installations = await Each(await All("/api/installations"), i => $"/api/installations/{i["id"]}");

            // Reserved time is on the calendar only, which answers for a quarter at a time.
            var blocks = new JsonArray();
            foreach (var appointment in (await Get(
                $"/api/appointments?from={DateTime.UtcNow.AddDays(-45):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(46):yyyy-MM-dd}"))!.AsArray())
            {
                if (appointment!["type"]!.GetValue<string>() == AppointmentTypeCodes.Block) blocks.Add(appointment.DeepClone());
            }
            Assert.NotEmpty(blocks);
            var daysOff = await All("/api/days-off");
            Assert.NotEmpty(daysOff);

            var fgas = new JsonArray();
            foreach (var quote in quotes)
            {
                foreach (var record in (await Get($"/api/fgas-records?quoteId={quote!["id"]}"))!.AsArray())
                {
                    fgas.Add(record!.DeepClone());
                }
            }
            foreach (var repair in repairs)
            {
                foreach (var record in (await Get($"/api/fgas-records?repairId={repair!["id"]}"))!.AsArray())
                {
                    fgas.Add(record!.DeepClone());
                }
            }

            var reference = new JsonObject();
            foreach (var kind in new[] { "installers", "operators", "client-sources", "products", "product-types", "service-items", "extra-types", "incentive-schemes", "price-lists" })
            {
                reference[kind] = await All($"/api/admin/{kind}");
            }

            var data = new JsonObject
            {
                ["recordedAt"] = DateTime.UtcNow.ToString("O"),
                ["responses"] = responses,
                ["products"] = products,
                ["clients"] = clients,
                ["quotes"] = quotes,
                ["repairs"] = repairs,
                ["installations"] = installations,
                ["blocks"] = blocks,
                ["daysOff"] = daysOff,
                ["fgasRecords"] = fgas,
                ["reference"] = reference,
                ["auditEntries"] = await All("/api/audit-entries"),
                ["erpExports"] = await Get("/api/erp-exports"),
            };

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Output))!);
            await File.WriteAllTextAsync(Output, data.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        }
        finally
        {
            await using var system = new AppDbContext(options, FixedTenantContext.System);
            await system.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>The real API pipeline and database registration on a real server, with the header-driven test sign-in.</summary>
    private sealed class PostgresApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Supabase:Url", "https://test.supabase.co");
            builder.UseSetting("Supabase:ServiceRoleKey", "test-key");
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("Edge:RateLimit:Enabled", "false");
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                        options.DefaultScheme = TestAuthHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
                services.AddHttpClient<SupabaseStorageHealthCheck>()
                    .ConfigurePrimaryHttpMessageHandler(() => new StubHandler(() => HttpStatusCode.OK));
            });
        }
    }
}
