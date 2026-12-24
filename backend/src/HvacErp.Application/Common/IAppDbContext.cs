using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Common;

/// <summary>
/// Persistence-agnostic view of the database used by Application services.
/// Implemented by HvacErp.Infrastructure's EF Core AppDbContext.
/// </summary>
public interface IAppDbContext
{
    /// <summary>
    /// The tenant and stores this context filters on and stamps. Services read it when a rule depends
    /// on the store being worked in (quote numbering, which store a new record goes to).
    /// </summary>
    ITenantContext Tenant { get; }

    DbSet<Tenant> Tenants { get; }
    DbSet<Store> Stores { get; }
    DbSet<TenantMembership> TenantMemberships { get; }
    DbSet<StoreAccess> StoreAccesses { get; }
    DbSet<AppUser> Users { get; }
    DbSet<Installer> Installers { get; }
    DbSet<Operator> Operators { get; }
    DbSet<ClientSource> ClientSources { get; }
    DbSet<ProductType> ProductTypes { get; }
    DbSet<ProductPriceList> ProductPriceLists { get; }
    DbSet<PriceListDiscountTier> PriceListDiscountTiers { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductPrice> ProductPrices { get; }
    DbSet<OutdoorUnitMatrix> OutdoorUnitMatrices { get; }
    DbSet<MatrixIndoorUnit> MatrixIndoorUnits { get; }
    DbSet<MatrixCombination> MatrixCombinations { get; }
    DbSet<ServiceItem> ServiceItems { get; }
    DbSet<ExtraType> ExtraTypes { get; }
    DbSet<IncentiveScheme> IncentiveSchemes { get; }
    DbSet<Client> Clients { get; }

    DbSet<VatOption> VatOptions { get; }
    DbSet<RepairStatus> RepairStatuses { get; }
    DbSet<QuoteStatus> QuoteStatuses { get; }
    DbSet<DuctSystemType> DuctSystemTypes { get; }
    DbSet<QuoteDepartment> QuoteDepartments { get; }
    DbSet<DaySlot> DaySlots { get; }
    DbSet<Refrigerant> Refrigerants { get; }
    DbSet<FGasRecordType> FGasRecordTypes { get; }

    DbSet<Quote> Quotes { get; }
    DbSet<QuoteProduct> QuoteProducts { get; }
    DbSet<DuctedUnit> DuctedUnits { get; }
    DbSet<DuctedUnitOutlet> DuctedUnitOutlets { get; }
    DbSet<QuoteServiceItem> QuoteServiceItems { get; }
    DbSet<QuoteExtra> QuoteExtras { get; }
    DbSet<QuoteIncentive> QuoteIncentives { get; }
    DbSet<ErpOrderExport> ErpOrderExports { get; }
    DbSet<QuoteStatusEvent> QuoteStatusEvents { get; }
    DbSet<QuoteAttachment> QuoteAttachments { get; }
    DbSet<QuoteFollowUp> QuoteFollowUps { get; }

    DbSet<Repair> Repairs { get; }
    DbSet<RepairServiceItem> RepairServiceItems { get; }
    DbSet<RepairScheduleEntry> RepairScheduleEntries { get; }
    DbSet<RepairStatusEvent> RepairStatusEvents { get; }

    DbSet<FGasRecord> FGasRecords { get; }
    DbSet<FGasRecordVoid> FGasRecordVoids { get; }

    /// <summary>Every kind of appointment; the kinds have sets of their own.</summary>
    DbSet<Appointment> Appointments { get; }
    DbSet<ScheduledInstallation> ScheduledInstallations { get; }
    DbSet<TimeBlock> TimeBlocks { get; }
    DbSet<AppointmentInstaller> AppointmentInstallers { get; }
    DbSet<DayOff> DaysOff { get; }
    DbSet<ClientFormerCode> ClientFormerCodes { get; }
    DbSet<ClientDistinction> ClientDistinctions { get; }

    DbSet<PortalBranding> PortalBrandings { get; }
    DbSet<TenantBranding> TenantBrandings { get; }
    DbSet<TenantErpConnection> TenantErpConnections { get; }
    DbSet<InstallationTimes> InstallationTimes { get; }
    DbSet<AttentionLimits> AttentionLimits { get; }
    DbSet<PdfTemplate> PdfTemplates { get; }

    /// <summary>The audit log: written by the context itself, read by the log's viewer. Never add to it by hand.</summary>
    DbSet<AuditEntry> AuditEntries { get; }

    /// <summary>How the deployment's background jobs stand: written by the job runner only.</summary>
    DbSet<JobState> Jobs { get; }

    /// <summary>Persists tracked changes.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins a transaction that holds the lock on <paramref name="scope"/> and <paramref name="key"/>,
    /// waiting while someone else holds it. Save inside it, then commit. Keep it short: every caller
    /// for the same key queues behind it.
    /// </summary>
    Task<IExclusiveTransaction> BeginExclusiveAsync(ExclusiveScope scope, int key, CancellationToken cancellationToken = default);
}
