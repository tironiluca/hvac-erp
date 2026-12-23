using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;
using static HvacErp.Application.Dtos.ClientMatchField;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// Who a client being entered may already be: the same tax code, number or e-mail however it was typed, and nobody of
/// another company. The same cases run in memory and, with <c>POSTGRES_TEST_CONNECTION</c>, as SQL.
/// </summary>
public class ClientMatchTests
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    private static readonly Client[] Registry =
    [
        new() { Code = "PERSON", FullName = "Person", City = "Springfield", TaxCode = "RSS MRA80A01 F205X", Mobile = "+39 333 123 4567", Email = "Person@Example.com" },
        new() { Code = "COMPANY", FullName = "Company", TaxCode = "IT01234567890", Phone = "(02) 555-0101" },
        new() { Code = "PARTNER", FullName = "Partner", Phone = "333.1234567", Email = "partner@example.com" },
        new() { Code = "EMPTY", FullName = "Nothing known" },
        new() { Code = "FILLER", FullName = "Filler", TaxCode = "00000000000", Phone = "0000000000", Email = "-" },
    ];

    /// <summary>What is typed, and the codes found with what they share.</summary>
    private static readonly (ClientMatchRequest Typed, (string Code, ClientMatchField[] Same)[] Found)[] Cases =
    [
        // A tax code is found whatever its spaces and case, and a VAT number with or without its country.
        (new(TaxCode: "rssmra80a01f205x", null, null, null), [("PERSON", [TaxCode])]),
        (new(TaxCode: "0123 4567 890", null, null, null), [("COMPANY", [TaxCode])]),
        (new(TaxCode: "it 01234567890", null, null, null), [("COMPANY", [TaxCode])]),
        // Part of one is not enough.
        (new(TaxCode: "4567890", null, null, null), []),
        // A number is found as phone or mobile, with or without its prefix.
        (new(null, Phone: "3331234567", null, null), [("PERSON", [Phone]), ("PARTNER", [Phone])]),
        (new(null, null, Mobile: "0039 333 1234567", null), [("PERSON", [Phone]), ("PARTNER", [Phone])]),
        (new(null, Phone: "+39 02 5550101", Mobile: "333 1234567", null), [("PERSON", [Phone]), ("COMPANY", [Phone]), ("PARTNER", [Phone])]),
        (new(null, null, null, Email: " person@example.COM "), [("PERSON", [Email])]),
        // The tax code comes first, then who shares more.
        (new(TaxCode: "01234567890", Phone: "3331234567", null, Email: "partner@example.com"),
            [("COMPANY", [TaxCode]), ("PARTNER", [Phone, Email]), ("PERSON", [Phone])]),
        // What was typed only to fill a field says nothing.
        (new(TaxCode: "00000000000", Phone: "0000000000", Mobile: "12", Email: "-"), []),
        (new(null, "", "  ", null), []),
    ];

    private static async Task CheckAsync(AppDbContext db)
    {
        db.Clients.AddRange(Registry.Select(c => new Client
        {
            Code = c.Code, FullName = c.FullName, City = c.City, TaxCode = c.TaxCode, Phone = c.Phone, Mobile = c.Mobile, Email = c.Email,
        }));
        await db.SaveChangesAsync();
        var sut = new ClientService(db, new FakeCurrentUser());

        foreach (var (typed, found) in Cases)
        {
            var matches = await sut.FindMatchesAsync(typed);

            Assert.Equal(found.Select(f => $"{f.Code}: {string.Join(", ", f.Same)}"), matches.Select(m => $"{m.Code}: {string.Join(", ", m.Same)}"));
            Assert.All(matches, m => Assert.Equal(m.Same.Contains(TaxCode), m.Strong));
        }

        var person = await db.Clients.SingleAsync(c => c.Code == "PERSON");
        var itself = await sut.FindMatchesAsync(new(person.TaxCode, person.Phone, person.Mobile, person.Email, person.Id));
        Assert.Equal(["PARTNER"], itself.Select(m => m.Code)); // not themselves
    }

    [Fact]
    public Task Finds_who_a_client_may_already_be() => CheckAsync(TestDb.Create());

    [Fact]
    public async Task Finds_them_in_postgres_and_only_in_the_company()
    {
        if (Server is null) return;

        AppDbContext Open(string database, ITenantContext tenant) => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}").UseSnakeCaseNamingConvention().Options, tenant);

        var database = $"hvac_erp_matches_{Guid.NewGuid():N}";
        await using var db = Open(database, TestDb.DefaultTenant);
        try
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO tenants (id, name, is_active, created_at) VALUES (2, 'Other company', true, now());
                INSERT INTO clients (tenant_id, code, full_name, tax_code, phone, email, concurrency_token)
                VALUES (2, 'THEIRS', 'Theirs', 'RSSMRA80A01F205X', '3331234567', 'person@example.com', gen_random_uuid());
                """);
            await CheckAsync(db);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Names_five_at_most()
    {
        var db = TestDb.Create();
        db.Clients.AddRange(Enumerable.Range(1, 9).Select(i => new Client { Code = $"C{i}", FullName = $"Office {i}", Phone = "02 5550199" }));
        await db.SaveChangesAsync();

        Assert.Equal(5, (await new ClientService(db, new FakeCurrentUser()).FindMatchesAsync(new(null, "025550199", null, null))).Count);
    }
}
