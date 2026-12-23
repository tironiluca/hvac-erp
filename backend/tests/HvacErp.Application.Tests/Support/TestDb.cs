using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Pricing;
using HvacErp.Application.Services;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Security;

namespace HvacErp.Application.Tests.Support;

/// <summary>
/// Spins up the real <see cref="AppDbContext"/> (same entity configurations as production) on the
/// EF Core in-memory provider, one isolated database per test. Relational-only behaviour (CHECK
/// constraints, FK RESTRICT, jsonb) is not exercised here — these tests target Application logic.
/// </summary>
public static class TestDb
{
    /// <summary>The tenant and store every test works in unless it asks for another.</summary>
    public static readonly ITenantContext DefaultTenant = FixedTenantContext.For(Tenant.DefaultId, Store.DefaultId);

    /// <summary>
    /// A context on a fresh database working for <paramref name="tenant"/> (default: tenant 1,
    /// store 1). Pass the same <paramref name="databaseName"/> to several calls to look at one
    /// database as different tenants. With <paramref name="user"/>, saves are made on that person's
    /// behalf and audited; without one, as by seeding, they are not.
    /// </summary>
    public static AppDbContext Create(ITenantContext? tenant = null, string? databaseName = null, ICurrentUser? user = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName ?? $"hvac-erp-tests-{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options, tenant ?? DefaultTenant, user);
    }

    /// <summary>The calendar over <paramref name="db"/>; who hears of a change is <paramref name="notifier"/>'s to say.</summary>
    public static AppointmentService CalendarOf(AppDbContext db, ICalendarNotifier? notifier = null, TimeProvider? clock = null)
    {
        var (user, told) = (new FakeCurrentUser("planner@example.com"), notifier ?? new RecordingCalendarNotifier());
        return new AppointmentService(
            db, new InstallationService(db, user, told), new RepairService(db, user, notifier: told), new TimeBlockService(db, user, told),
            user, told, clock ?? TimeProvider.System);
    }

    /// <summary>The three VAT rows exactly as seeded in production (legacy literals).</summary>
    public static void SeedVatOptions(AppDbContext db)
    {
        db.VatOptions.AddRange(
            new VatOption { Code = VatCodes.Standard22, Label = "IVA 22%", BlendShape = VatBlendShapes.Split, MachinesMultiplier = 1.22m, InstallationMultiplier = 2.2m },
            new VatOption { Code = VatCodes.Reduced10, Label = "IVA 10%", BlendShape = VatBlendShapes.Flat, MachinesMultiplier = 1.1m, InstallationMultiplier = 1m },
            new VatOption { Code = VatCodes.Exempt, Label = "Esente", BlendShape = VatBlendShapes.None, MachinesMultiplier = 1m, InstallationMultiplier = 1m });
    }

    /// <summary>The three day slots, all offered.</summary>
    public static void SeedDaySlots(AppDbContext db)
    {
        db.DaySlots.AddRange(
            new DaySlot { Code = DaySlotCodes.Morning, Label = "Morning", SortOrder = 1 },
            new DaySlot { Code = DaySlotCodes.Afternoon, Label = "Afternoon", SortOrder = 2 },
            new DaySlot { Code = DaySlotCodes.FullDay, Label = "Full day", SortOrder = 3 });
        db.SaveChanges();
    }

    /// <summary>The kinds of F-Gas record as seeded, and three refrigerants, one of them retired (R404A).</summary>
    public static void SeedFGasLookups(AppDbContext db)
    {
        db.Refrigerants.AddRange(
            new Refrigerant { Code = "R32", Label = "R32", Gwp = 675m, SafetyClass = "A2L", SortOrder = 1 },
            new Refrigerant { Code = "R410A", Label = "R410A", Gwp = 2088m, SafetyClass = "A1", SortOrder = 2 },
            new Refrigerant { Code = "R404A", Label = "R404A", Gwp = 3922m, SortOrder = 3, Active = false });
        db.FGasRecordTypes.AddRange(
            new FGasRecordType { Code = FGasRecordTypeCodes.InitialCharge, Label = "Initial charge", Movement = FGasMovements.Charge, SortOrder = 1 },
            new FGasRecordType { Code = FGasRecordTypeCodes.TopUp, Label = "Top-up", Movement = FGasMovements.Charge, SortOrder = 2 },
            new FGasRecordType { Code = FGasRecordTypeCodes.Recovery, Label = "Recovery", Movement = FGasMovements.Recovery, SortOrder = 3 },
            new FGasRecordType { Code = FGasRecordTypeCodes.LeakCheck, Label = "Leak check", Movement = FGasMovements.None, SortOrder = 4 });
        db.SaveChanges();
    }

    /// <summary>Base installation prices keyed by internal-unit count (Mono…Penta).</summary>
    public static void SeedBaseInstallationItems(AppDbContext db)
    {
        db.ServiceItems.AddRange(
            new ServiceItem { Code = InstallationCostItems.BaseSystemPriceFor(1), Name = "Single split", Price = 400m },
            new ServiceItem { Code = InstallationCostItems.BaseSystemPriceFor(2), Name = "Dual split", Price = 600m },
            new ServiceItem { Code = InstallationCostItems.BaseSystemPriceFor(3), Name = "Trial split", Price = 800m },
            new ServiceItem { Code = InstallationCostItems.BaseSystemPriceFor(4), Name = "Quad split", Price = 1000m },
            new ServiceItem { Code = InstallationCostItems.BaseSystemPriceFor(5), Name = "Penta split", Price = 1200m });
    }

    public static ProductPriceList AddPriceList(AppDbContext db, params decimal[] tierPercentages)
    {
        var priceList = new ProductPriceList { Description = "Test list" };
        for (var i = 0; i < tierPercentages.Length; i++)
        {
            priceList.DiscountTiers.Add(new PriceListDiscountTier { TierOrder = i + 1, Percentage = tierPercentages[i] });
        }
        db.ProductPriceLists.Add(priceList);
        return priceList;
    }

    /// <summary>Adds the default incentive schemes (<see cref="IncentiveSchemeDefaults"/>) and returns them by code.</summary>
    public static Dictionary<string, IncentiveScheme> SeedIncentiveSchemes(AppDbContext db)
    {
        var schemes = IncentiveSchemeDefaults.All();
        db.IncentiveSchemes.AddRange(schemes);
        db.SaveChanges();
        return schemes.ToDictionary(s => s.Code);
    }

    public static Product AddProduct(
        AppDbContext db,
        ProductPriceList priceList,
        decimal price,
        string brand = "Daikin",
        string gas = "R32",
        decimal? maxBtu = null,
        decimal? power = null,
        decimal? pricePrepared = null,
        decimal? priceNotPrepared = null,
        decimal? hydronicPrice = null,
        bool isHydronic = false)
    {
        var product = new Product
        {
            PriceList = priceList,
            Brand = brand,
            Model = $"M-{Guid.NewGuid():N}"[..10],
            Price = price,
            PricePrepared = pricePrepared,
            PriceNotPrepared = priceNotPrepared,
            HydronicPrice = hydronicPrice,
            IsHydronic = isHydronic,
            RefrigerantGas = gas,
            MaxBtu = maxBtu,
            Power = power,
        };
        db.Products.Add(product);
        return product;
    }

    public static Client AddClient(AppDbContext db, string code = "CP0001", string name = "Mario Rossi")
    {
        var client = new Client { Code = code, FullName = name, City = "Milano" };
        db.Clients.Add(client);
        return client;
    }

    /// <summary>
    /// The tenant row itself (the in-memory database starts without one), active unless told
    /// otherwise. Idempotent.
    /// </summary>
    public static Tenant EnsureTenant(AppDbContext db, int tenantId = Tenant.DefaultId, string? name = null)
    {
        var tenant = db.Tenants.Local.FirstOrDefault(t => t.Id == tenantId) ?? db.Tenants.FirstOrDefault(t => t.Id == tenantId);
        if (tenant is null)
        {
            tenant = new Tenant { Id = tenantId, Name = name ?? $"Company {tenantId}" };
            db.Tenants.Add(tenant);
        }
        return tenant;
    }

    /// <summary>
    /// Switches the ERP integration on for <paramref name="tenantId"/> (the context's own tenant unless
    /// it is the system context) through <paramref name="provider"/>.
    /// </summary>
    public static TenantErpConnection AddErpConnection(
        AppDbContext db, string provider, int tenantId = Tenant.DefaultId, string baseUrl = "https://erp.example.com/api")
    {
        EnsureTenant(db, tenantId);
        var connection = new TenantErpConnection { TenantId = tenantId, Provider = provider, BaseUrl = baseUrl, Enabled = true };
        db.TenantErpConnections.Add(connection);
        return connection;
    }
}

/// <summary>The real secret protector with a fixed test key.</summary>
public static class TestSecrets
{
    /// <summary>A protector configured with a test key.</summary>
    public static AesGcmSecretProtector Protector(string key = "test-encryption-key-of-at-least-32-chars") =>
        new(Microsoft.Extensions.Options.Options.Create(new SecretsOptions { EncryptionKey = key }));

    /// <summary>A protector of a server without an encryption key.</summary>
    public static AesGcmSecretProtector Unconfigured() =>
        new(Microsoft.Extensions.Options.Options.Create(new SecretsOptions()));
}

/// <summary>A fixed caller identity for audit-stamping assertions.</summary>
public sealed class FakeCurrentUser(string? name = "tester@example.com", string? id = "user-1", UserRole? role = UserRole.Sales) : ICurrentUser
{
    public string? Id { get; } = id;
    public string? Name { get; } = name;
    public UserRole? Role { get; } = role;
}

/// <summary>Records every calendar fan-out call so tests can assert on them.</summary>
public sealed class RecordingCalendarNotifier : ICalendarNotifier
{
    public List<AppointmentDto> Changed { get; } = [];
    public List<int> Deleted { get; } = [];

    public Task AppointmentChangedAsync(AppointmentDto appointment, CancellationToken cancellationToken = default)
    {
        Changed.Add(appointment);
        return Task.CompletedTask;
    }

    public Task AppointmentDeletedAsync(int appointmentId, int storeId, CancellationToken cancellationToken = default)
    {
        Deleted.Add(appointmentId);
        return Task.CompletedTask;
    }
}

/// <summary>Storage that keeps everything in memory and records what was asked of it.</summary>
public sealed class FakeStorage : IFileStorageService
{
    /// <summary>Private documents by path.</summary>
    public Dictionary<string, StoredFile> Documents { get; } = [];

    /// <summary>Public assets by path.</summary>
    public Dictionary<string, StoredFile> PublicAssets { get; } = [];

    /// <summary>Paths <see cref="TryDeleteAsync"/> was called with, whether or not it succeeded.</summary>
    public List<string> DeleteRequests { get; } = [];

    /// <summary>Makes deletes fail, as when storage is unreachable.</summary>
    public bool DeleteSucceeds { get; set; } = true;

    public static string SignedUrl(string path, TimeSpan lifetime) =>
        $"https://storage.example/signed/{path}?expiresIn={(int)lifetime.TotalSeconds}";

    public async Task<string> UploadAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        Documents[path] = await ReadAsync(content, contentType, cancellationToken);
        return path;
    }

    public async Task<string> UploadPublicAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        PublicAssets[path] = await ReadAsync(content, contentType, cancellationToken);
        return PublicPrefix + path;
    }

    public Task<string> CreateSignedUrlAsync(string path, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        Documents.ContainsKey(path)
            ? Task.FromResult(SignedUrl(path, lifetime))
            : throw new NotFoundException("Stored file", path);

    public Task<bool> TryDeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        DeleteRequests.Add(path);
        return Task.FromResult(DeleteSucceeds && Documents.Remove(path));
    }

    public Task<StoredFile?> TryDownloadDocumentAsync(string path, CancellationToken cancellationToken = default) =>
        Task.FromResult(Documents.GetValueOrDefault(path));

    /// <summary>The bytes of a public asset uploaded here, by its URL; null for any other URL.</summary>
    public Task<byte[]?> TryDownloadAsync(string url, CancellationToken cancellationToken = default) =>
        Task.FromResult(url.StartsWith(PublicPrefix, StringComparison.Ordinal)
                        && PublicAssets.TryGetValue(url[PublicPrefix.Length..], out var file)
            ? file.Content
            : null);

    private const string PublicPrefix = "https://storage.example/public/";

    private static async Task<StoredFile> ReadAsync(Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        return new StoredFile(copy.ToArray(), contentType);
    }
}

/// <summary>Stands in for the identity provider: hands out account ids and remembers who was invited.</summary>
public sealed class FakeInviter : IIdentityInviter
{
    /// <summary>E-mail, landing page and the account id issued.</summary>
    public List<(string Email, string? RedirectTo, Guid AccountId)> Invitations { get; } = [];

    /// <summary>E-mails the provider already has an account for.</summary>
    public HashSet<string> ExistingAccounts { get; } = [];

    public Task<Guid> InviteAsync(string email, string? redirectTo, CancellationToken cancellationToken = default)
    {
        if (ExistingAccounts.Contains(email))
        {
            throw new ConflictException($"An account for {email} already exists.");
        }

        var accountId = Guid.NewGuid();
        Invitations.Add((email, redirectTo, accountId));
        return Task.FromResult(accountId);
    }
}
