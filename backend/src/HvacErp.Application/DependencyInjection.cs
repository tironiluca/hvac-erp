using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HvacErp.Application.Erp;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Jobs;
using HvacErp.Application.Services;

namespace HvacErp.Application;

/// <summary>Composition-root helpers for the Application layer.</summary>
public static class DependencyInjection
{
    /// <summary>Registers every Application service (pricing, numbering, workflow, PDF orchestration, lookups, settings).</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IQuoteNumberingService, QuoteNumberingService>();
        services.AddScoped<IQuotePricingService, QuotePricingService>();
        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<IQuotePdfService, QuotePdfService>();
        services.AddScoped<IQuoteAttachmentService, QuoteAttachmentService>();
        services.AddScoped<IQuoteFollowUpService, QuoteFollowUpService>();
        services.AddScoped<IClientService, ClientService>();
        services.AddScoped<IRepairService, RepairService>();
        services.AddScoped<IRepairPdfService, RepairPdfService>();
        services.AddScoped<IInstallationService, InstallationService>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<ITimeBlockService, TimeBlockService>();
        services.AddScoped<IDayOffService, DayOffService>();
        services.AddScoped<IInstallationTimesService, InstallationTimesService>();
        services.AddScoped<IAttentionLimitsService, AttentionLimitsService>();
        services.AddScoped<IUnitMatrixService, UnitMatrixService>();
        services.AddScoped<IInstallationPdfService, InstallationPdfService>();
        services.AddScoped<ILookupService, LookupService>();
        services.AddScoped<IStructuralLookupService, StructuralLookupService>();
        services.AddScoped<IFGasRecordService, FGasRecordService>();
        services.AddScoped<IBrandingService, BrandingService>();
        services.AddScoped<IPdfTemplateService, PdfTemplateService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IOperationsStatisticsService, OperationsStatisticsService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IErpExportService, ErpExportService>();
        services.AddScoped<IErpConnections, ErpConnections>();
        services.AddScoped<IErpConnectionService, ErpConnectionService>();
        services.AddScoped<IAccessService, AccessService>();
        services.AddScoped<ITenantAdministrationService, TenantAdministrationService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IJobStatusService, JobStatusService>();
        services.AddScoped<IReferenceListService, ReferenceListService>();
        services.AddScoped<ICatalogueService, CatalogueService>();
        services.AddScoped<IProductAdminService, ProductAdminService>();
        services.AddScoped<IClientDataService, ClientDataService>();
        services.AddScoped<IClientMergeService, ClientMergeService>();
        services.AddScoped<IClientOverviewService, ClientOverviewService>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
