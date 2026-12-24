using HvacErp.Domain.Entities;

namespace HvacErp.Infrastructure.Persistence.Auditing;

/// <summary>How changes to one kind of record are written to the audit log.</summary>
/// <param name="DeletesOnly">
/// Only deletions are recorded. For records whose every edit already leaves a trace (quotes and
/// repairs keep a status history) or is routine, while removing one loses evidence.
/// </param>
/// <param name="Hidden">Properties recorded as changed without their values: secrets.</param>
internal sealed record AuditPolicy(bool DeletesOnly = false, params string[] Hidden);

/// <summary>
/// The records whose changes are audited: who may work where (companies, stores, members and their
/// store access), the company's settings, the catalogue and its prices, days off, and clients — and the
/// deletion of business records. Anything not listed is not audited.
/// <para>
/// Every column is recorded with its old and new value except the key, the tenant and the
/// row's own last-saved stamp, a <see cref="AuditPolicy.Hidden"/> secret, and a <c>jsonb</c>
/// document (a drawing, a template), which shows only that it changed. Long text is cut.
/// </para>
/// </summary>
internal static class AuditedEntities
{
    private static readonly AuditPolicy Full = new();
    private static readonly AuditPolicy Deletions = new(DeletesOnly: true);

    private static readonly Dictionary<Type, AuditPolicy> Policies = new()
    {
        // Access.
        [typeof(Tenant)] = Full,
        [typeof(Store)] = Full,
        [typeof(TenantMembership)] = Full,
        [typeof(StoreAccess)] = Full,
        // The company's settings.
        [typeof(TenantBranding)] = Full,
        [typeof(TenantErpConnection)] = new(Hidden: nameof(TenantErpConnection.ApiKeyProtected)),
        [typeof(PdfTemplate)] = Full,
        [typeof(InstallationTimes)] = Full,
        [typeof(AttentionLimits)] = Full,
        // Catalogue, prices and reference data.
        [typeof(Product)] = Full,
        // Not the matrix's combinations: a unit can have hundreds, and one file replaces them all.
        [typeof(OutdoorUnitMatrix)] = Full,
        [typeof(MatrixIndoorUnit)] = Full,
        [typeof(ProductPriceList)] = Full,
        [typeof(PriceListDiscountTier)] = Full,
        [typeof(ServiceItem)] = Full,
        [typeof(ExtraType)] = Full,
        [typeof(IncentiveScheme)] = Full,
        [typeof(ProductType)] = Full,
        [typeof(Installer)] = new(Hidden: nameof(Installer.CalendarFeedHash)),
        [typeof(Operator)] = Full,
        [typeof(ClientSource)] = Full,
        [typeof(DayOff)] = Full,
        // People the company works for.
        [typeof(Client)] = Full,
        // Business records: removing one is what must leave a trace.
        [typeof(Quote)] = Deletions,
        [typeof(Repair)] = Deletions,
        [typeof(ScheduledInstallation)] = Deletions,
        [typeof(RepairScheduleEntry)] = Deletions,
        [typeof(TimeBlock)] = Deletions,
        [typeof(FGasRecord)] = Deletions,
    };

    /// <summary>Properties never recorded: they describe the save itself, not the record.</summary>
    internal static readonly HashSet<string> Skipped = ["TenantId", "UpdatedAt", "UpdatedBy", nameof(IEditedRecord.ConcurrencyToken)];

    /// <summary>The longest text value kept; longer values are cut and end with an ellipsis.</summary>
    internal const int MaxTextLength = 500;

    /// <summary>The policy of <paramref name="type"/>, or null when its changes are not audited.</summary>
    public static AuditPolicy? For(Type type) => Policies.GetValueOrDefault(type);

    /// <summary>Every audited entity, for tests and the viewer's filter.</summary>
    public static IReadOnlyCollection<Type> Types => Policies.Keys;
}
