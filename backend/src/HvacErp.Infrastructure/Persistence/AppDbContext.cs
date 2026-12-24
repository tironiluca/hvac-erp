using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Infrastructure.Erp;
using HvacErp.Infrastructure.Persistence.Auditing;
using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence;

/// <summary>
/// EF Core context over Supabase Postgres; implements <see cref="Application.Common.IAppDbContext"/>
/// and stores every <see cref="DateTime"/> as UTC.
/// <para>
/// <b>Tenant isolation lives here.</b> Every <see cref="ITenantOwned"/> entity gets a global query
/// filter on the <see cref="ITenantContext"/>'s tenant (and, for <see cref="IStoreOwned"/>, its
/// stores); every save stamps the tenant / store on new rows and refuses a write into another
/// tenant. A context without a tenant sees no tenant-owned row and can insert none — the safe
/// default for anything that forgot to say who it works for.
/// </para>
/// <para>
/// <b>So does the audit trail.</b> When a person is behind the save (<see cref="ICurrentUser"/>),
/// every change to an audited record (<see cref="AuditedEntities"/>) is written to
/// <c>audit_entries</c> in the same transaction. Seeding and the background workers have no person
/// behind them and write none.
/// </para>
/// </summary>
public class AppDbContext : DbContext, IAppDbContext
{
    private readonly ITenantContext _requestTenant;
    private readonly ICurrentUser? _user;

    // The innermost AsSystem / AsTenant scope, or null outside any.
    private ITenantContext? _scopeTenant;

    /// <summary>A context with no tenant: tenant-owned sets read empty and refuse inserts.</summary>
    public AppDbContext(DbContextOptions<AppDbContext> options) : this(options, FixedTenantContext.None)
    {
    }

    /// <summary>
    /// A context working for <paramref name="tenant"/> (resolved per request by the API), on behalf of
    /// <paramref name="user"/> — the person whose changes it audits; none, or one with no id, audits nothing.
    /// </summary>
    [ActivatorUtilitiesConstructor]
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant, ICurrentUser? user = null) : base(options)
    {
        _requestTenant = tenant;
        _user = user;
    }

    // What the context works for right now: an explicit scope when one is open, else the request.
    private ITenantContext ActiveTenant => _scopeTenant ?? _requestTenant;

    /// <inheritdoc />
    public ITenantContext Tenant => ActiveTenant;

    // Read by the global query filters; EF evaluates context members per query, so one cached
    // model serves every tenant.
    private bool TenantFilterOff => ActiveTenant.IsSystem;
    private int CurrentTenantId => ActiveTenant.TenantId ?? 0;
    private int[] CurrentStoreIds => ActiveTenant.StoreIds as int[] ?? [.. ActiveTenant.StoreIds];

    /// <summary>
    /// Switches this context to the trusted cross-tenant mode until the returned scope is disposed:
    /// filters off, nothing stamped, so every row written must carry its tenant. For in-process code
    /// with no caller behind it (outbox workers, sign-in resolution, seeding) — never for a request's
    /// business logic, which is why it is not on <see cref="IAppDbContext"/>.
    /// </summary>
    public IDisposable AsSystem() => new TenantScope(this, FixedTenantContext.System);

    /// <summary>
    /// Makes this context work for <paramref name="tenantId"/> and one of its stores until the
    /// returned scope is disposed, whoever the caller is. For setting up a tenant the caller is not
    /// a member of — creating it and seeding its defaults — in the same unit of work. Like
    /// <see cref="AsSystem"/> it is deliberately absent from <see cref="IAppDbContext"/>.
    /// </summary>
    public IDisposable AsTenant(int tenantId, int storeId) => new TenantScope(this, FixedTenantContext.For(tenantId, storeId));

    /// <summary>Swaps the tenant the context works for and puts the previous one back when disposed.</summary>
    private sealed class TenantScope : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly ITenantContext? _previous;
        private bool _disposed;

        public TenantScope(AppDbContext context, ITenantContext tenant)
        {
            _context = context;
            _previous = context._scopeTenant;
            context._scopeTenant = tenant;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _context._scopeTenant = _previous;
            }
        }
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<StoreAccess> StoreAccesses => Set<StoreAccess>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Installer> Installers => Set<Installer>();
    public DbSet<Operator> Operators => Set<Operator>();
    public DbSet<ClientSource> ClientSources => Set<ClientSource>();
    public DbSet<ProductType> ProductTypes => Set<ProductType>();
    public DbSet<ProductPriceList> ProductPriceLists => Set<ProductPriceList>();
    public DbSet<PriceListDiscountTier> PriceListDiscountTiers => Set<PriceListDiscountTier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPrice> ProductPrices => Set<ProductPrice>();
    public DbSet<OutdoorUnitMatrix> OutdoorUnitMatrices => Set<OutdoorUnitMatrix>();
    public DbSet<MatrixIndoorUnit> MatrixIndoorUnits => Set<MatrixIndoorUnit>();
    public DbSet<MatrixCombination> MatrixCombinations => Set<MatrixCombination>();
    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<ExtraType> ExtraTypes => Set<ExtraType>();
    public DbSet<IncentiveScheme> IncentiveSchemes => Set<IncentiveScheme>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ClientFormerCode> ClientFormerCodes => Set<ClientFormerCode>();
    public DbSet<ClientDistinction> ClientDistinctions => Set<ClientDistinction>();

    public DbSet<VatOption> VatOptions => Set<VatOption>();
    public DbSet<RepairStatus> RepairStatuses => Set<RepairStatus>();
    public DbSet<QuoteStatus> QuoteStatuses => Set<QuoteStatus>();
    public DbSet<DuctSystemType> DuctSystemTypes => Set<DuctSystemType>();
    public DbSet<QuoteDepartment> QuoteDepartments => Set<QuoteDepartment>();
    public DbSet<DaySlot> DaySlots => Set<DaySlot>();
    public DbSet<Refrigerant> Refrigerants => Set<Refrigerant>();
    public DbSet<FGasRecordType> FGasRecordTypes => Set<FGasRecordType>();

    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteProduct> QuoteProducts => Set<QuoteProduct>();
    public DbSet<DuctedUnit> DuctedUnits => Set<DuctedUnit>();
    public DbSet<DuctedUnitOutlet> DuctedUnitOutlets => Set<DuctedUnitOutlet>();
    public DbSet<QuoteServiceItem> QuoteServiceItems => Set<QuoteServiceItem>();
    public DbSet<QuoteExtra> QuoteExtras => Set<QuoteExtra>();
    public DbSet<QuoteIncentive> QuoteIncentives => Set<QuoteIncentive>();
    public DbSet<ErpOrderExport> ErpOrderExports => Set<ErpOrderExport>();
    public DbSet<MockErpOrder> MockErpOrders => Set<MockErpOrder>();
    public DbSet<QuoteStatusEvent> QuoteStatusEvents => Set<QuoteStatusEvent>();
    public DbSet<QuoteAttachment> QuoteAttachments => Set<QuoteAttachment>();
    public DbSet<QuoteFollowUp> QuoteFollowUps => Set<QuoteFollowUp>();

    public DbSet<Repair> Repairs => Set<Repair>();
    public DbSet<RepairServiceItem> RepairServiceItems => Set<RepairServiceItem>();
    public DbSet<RepairScheduleEntry> RepairScheduleEntries => Set<RepairScheduleEntry>();
    public DbSet<RepairStatusEvent> RepairStatusEvents => Set<RepairStatusEvent>();

    public DbSet<FGasRecord> FGasRecords => Set<FGasRecord>();
    public DbSet<FGasRecordVoid> FGasRecordVoids => Set<FGasRecordVoid>();

    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ScheduledInstallation> ScheduledInstallations => Set<ScheduledInstallation>();
    public DbSet<TimeBlock> TimeBlocks => Set<TimeBlock>();
    public DbSet<AppointmentInstaller> AppointmentInstallers => Set<AppointmentInstaller>();
    public DbSet<DayOff> DaysOff => Set<DayOff>();

    public DbSet<PortalBranding> PortalBrandings => Set<PortalBranding>();
    public DbSet<TenantBranding> TenantBrandings => Set<TenantBranding>();
    public DbSet<TenantErpConnection> TenantErpConnections => Set<TenantErpConnection>();
    public DbSet<InstallationTimes> InstallationTimes => Set<InstallationTimes>();
    public DbSet<AttentionLimits> AttentionLimits => Set<AttentionLimits>();
    public DbSet<PdfTemplate> PdfTemplates => Set<PdfTemplate>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<JobState> Jobs => Set<JobState>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // A filter belongs to the root of a hierarchy; the classes derived from it follow.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(e => e.BaseType is null).Select(e => e.ClrType).ToList())
        {
            var filter = typeof(IStoreOwned).IsAssignableFrom(entityType) ? nameof(ApplyStoreFilter)
                : typeof(ITenantOwned).IsAssignableFrom(entityType) ? nameof(ApplyTenantFilter)
                : null;
            if (filter is not null)
            {
                typeof(AppDbContext).GetMethod(filter, BindingFlags.Instance | BindingFlags.NonPublic)!
                    .MakeGenericMethod(entityType)
                    .Invoke(this, [modelBuilder]);
            }
        }
    }

    private void ApplyTenantFilter<T>(ModelBuilder modelBuilder) where T : class, ITenantOwned =>
        modelBuilder.Entity<T>()
            .HasQueryFilter(e => TenantFilterOff || e.TenantId == CurrentTenantId);

    private void ApplyStoreFilter<T>(ModelBuilder modelBuilder) where T : class, IStoreOwned =>
        modelBuilder.Entity<T>()
            .HasQueryFilter(e => TenantFilterOff || (e.TenantId == CurrentTenantId && CurrentStoreIds.Contains(e.StoreId)))
            .HasIndex(e => new { e.TenantId, e.StoreId });

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ProductPriceRecorder.Record(this, _user?.Name);
        ApplyTenantRules();
        var audit = CaptureAudit(acceptAllChangesOnSuccess);
        if (audit is null)
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        using var transaction = OwnsAuditTransaction() ? Database.BeginTransaction() : null;
        var saved = base.SaveChanges(acceptAllChangesOnSuccess);
        var entries = WriteAudit(audit);
        base.SaveChanges(acceptAllChangesOnSuccess: true);
        transaction?.Commit();
        Forget(entries);
        return saved;
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ProductPriceRecorder.Record(this, _user?.Name);
        ApplyTenantRules();
        var audit = CaptureAudit(acceptAllChangesOnSuccess);
        if (audit is null)
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        await using var transaction = OwnsAuditTransaction() ? await Database.BeginTransactionAsync(cancellationToken) : null;
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        var entries = WriteAudit(audit);
        await base.SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        Forget(entries);
        return saved;
    }

    /// <summary>
    /// The audited changes of this save, or null when there are none or nobody is behind it. The
    /// entries are written by a second save once the first has assigned the new rows' keys, which is
    /// why the first must accept its changes: otherwise the second would save them again.
    /// </summary>
    private List<AuditRecorder.Pending>? CaptureAudit(bool acceptAllChangesOnSuccess)
    {
        if (_user?.Id is null)
        {
            return null;
        }
        var pending = AuditRecorder.Capture(ChangeTracker);
        if (pending.Count == 0)
        {
            return null;
        }
        if (!acceptAllChangesOnSuccess)
        {
            throw new NotSupportedException("A save that changes audited records must accept its changes.");
        }
        return pending;
    }

    // The change and its entries commit together: open a transaction unless the caller has one (an
    // exclusive scope) or the provider has none (the in-memory one the tests use).
    private bool OwnsAuditTransaction() => Database.IsRelational() && Database.CurrentTransaction is null;

    private List<AuditEntry> WriteAudit(List<AuditRecorder.Pending> pending)
    {
        var entries = AuditRecorder.Complete(pending, DateTime.UtcNow, _user?.Id, _user?.Name);
        AuditEntries.AddRange(entries);
        return entries;
    }

    // Written entries are never read back through this context: stop tracking them.
    private void Forget(List<AuditEntry> entries)
    {
        foreach (var entry in entries)
        {
            Entry(entry).State = EntityState.Detached;
        }
    }

    /// <inheritdoc />
    public Task<IExclusiveTransaction> BeginExclusiveAsync(ExclusiveScope scope, int key, CancellationToken cancellationToken = default) =>
        ExclusiveTransaction.BeginAsync(this, scope, key, cancellationToken);

    /// <summary>
    /// Stamps the tenant (and store) on new rows and refuses any write outside the caller's tenant
    /// and stores. The query filters already keep foreign rows out of reach; this catches the cases
    /// a filter cannot — an id set by hand, an attached entity, a row moved between tenants.
    /// </summary>
    private void ApplyTenantRules()
    {
        var system = TenantFilterOff;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added when system:
                    if (entry.Entity.TenantId == 0)
                    {
                        throw new InvalidOperationException(
                            $"{entry.Metadata.ClrType.Name} was added in the system context without a tenant.");
                    }
                    break;
                case EntityState.Added:
                    StampNew(entry);
                    break;
                case EntityState.Modified or EntityState.Deleted when !system:
                    GuardExisting(entry);
                    break;
            }
        }
    }

    private void StampNew(EntityEntry<ITenantOwned> entry)
    {
        var tenantId = ActiveTenant.RequireTenantId();
        if (entry.Entity.TenantId == 0)
        {
            entry.Entity.TenantId = tenantId;
        }
        else if (entry.Entity.TenantId != tenantId)
        {
            throw new ForbiddenException("You cannot write to another company's data.");
        }

        if (entry.Entity is IStoreOwned stored)
        {
            if (stored.StoreId == 0)
            {
                stored.StoreId = ActiveTenant.RequireStoreId();
            }
            else if (!ActiveTenant.CanAccessStore(stored.StoreId))
            {
                throw new ForbiddenException("You do not work in that store.");
            }
        }
    }

    private void GuardExisting(EntityEntry<ITenantOwned> entry)
    {
        var tenantId = ActiveTenant.RequireTenantId();
        var tenant = entry.Property(e => e.TenantId);
        if (tenant.OriginalValue != tenantId || tenant.CurrentValue != tenantId)
        {
            throw new ForbiddenException("You cannot write to another company's data.");
        }

        if (entry.Entity is IStoreOwned stored)
        {
            var originalStore = (int)entry.Property(nameof(IStoreOwned.StoreId)).OriginalValue!;
            if (!ActiveTenant.CanAccessStore(originalStore) || !ActiveTenant.CanAccessStore(stored.StoreId))
            {
                throw new ForbiddenException("You do not work in that store.");
            }
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveColumnType("numeric(12,2)");

        // All columns are `timestamp with time zone`, which Npgsql only accepts Kind=Utc for.
        // DTOs deserialized from JSON without an offset (e.g. date-only values) come in as
        // Kind=Unspecified, so normalize every DateTime to UTC on the way in/out rather than
        // relying on every call site to remember to do it.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    private class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => ToUtc(v),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? ToUtc(v.Value) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
