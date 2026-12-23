using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.ILookupService"/> over EF Core (read-only).</summary>
public class LookupService(IAppDbContext context) : ILookupService
{
    public async Task<List<InstallerDto>> GetInstallersAsync(CancellationToken cancellationToken = default) =>
        await context.Installers.OrderBy(i => i.Name)
            .Select(i => new InstallerDto(
                i.Id, i.Name, i.Mobile, i.Email, i.Department, i.Crew, i.Active, i.FGasCertificateNumber, i.FGasCertificateExpiresOn,
                i.StoreId, i.Store == null ? null : i.Store.Name))
            .ToListAsync(cancellationToken);

    public async Task<List<OperatorDto>> GetOperatorsAsync(CancellationToken cancellationToken = default) =>
        await context.Operators.OrderBy(o => o.Name)
            .Select(o => new OperatorDto(o.Id, o.Code, o.Name, o.Extension, o.Email, o.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<ClientSourceDto>> GetClientSourcesAsync(CancellationToken cancellationToken = default) =>
        await context.ClientSources.OrderBy(s => s.Description)
            .Select(s => new ClientSourceDto(s.Id, s.Description, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<ProductTypeDto>> GetProductTypesAsync(CancellationToken cancellationToken = default) =>
        await context.ProductTypes.OrderBy(t => t.Name)
            .Select(t => new ProductTypeDto(t.Id, t.Name, t.Description))
            .ToListAsync(cancellationToken);

    public async Task<List<ServiceItemDto>> GetServiceItemsAsync(CancellationToken cancellationToken = default) =>
        await context.ServiceItems.OrderBy(s => s.Name)
            .Select(s => new ServiceItemDto(s.Id, s.Code, s.Name, s.Description, s.Price, s.ProductTypeId, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<ExtraTypeDto>> GetExtraTypesAsync(CancellationToken cancellationToken = default) =>
        await context.ExtraTypes.OrderBy(e => e.SortOrder).ThenBy(e => e.Label)
            .Select(e => new ExtraTypeDto(
                e.Id, e.Code, e.Label, e.Description, e.DefaultPrice, e.QuantityBased, e.ExcludedFromVat, e.SortOrder, e.Active, e.InstallationHours))
            .ToListAsync(cancellationToken);

    public async Task<List<ProductPriceListDto>> GetProductPriceListsAsync(CancellationToken cancellationToken = default) =>
        await context.ProductPriceLists.OrderBy(p => p.Description)
            .Select(p => new ProductPriceListDto(p.Id, p.Description, p.Vat, p.Markup, p.CoversExternalCode))
            .ToListAsync(cancellationToken);

    public async Task<List<VatOptionDto>> GetVatOptionsAsync(CancellationToken cancellationToken = default) =>
        await context.VatOptions.OrderBy(v => v.SortOrder)
            .Select(v => new VatOptionDto(
                v.Code, v.Label, v.Color, v.SortOrder, v.BlendShape, v.MachinesMultiplier, v.InstallationMultiplier, v.PdfLabel, v.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<RepairStatusDto>> GetRepairStatusesAsync(CancellationToken cancellationToken = default) =>
        await context.RepairStatuses.OrderBy(s => s.SortOrder)
            .Select(s => new RepairStatusDto(
                s.Code, s.Label, s.Description, s.Color, s.SortOrder, s.LegacyOrdinal, s.IsTerminal, s.RequiresDirectAssistance, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<LookupItemDto>> GetQuoteStatusesAsync(CancellationToken cancellationToken = default) =>
        await context.QuoteStatuses.OrderBy(s => s.SortOrder)
            .Select(s => new LookupItemDto(s.Code, s.Label, s.Description, s.Color, s.SortOrder, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<LookupItemDto>> GetDuctSystemTypesAsync(CancellationToken cancellationToken = default) =>
        await context.DuctSystemTypes.OrderBy(s => s.SortOrder)
            .Select(s => new LookupItemDto(s.Code, s.Label, s.Description, s.Color, s.SortOrder, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<LookupItemDto>> GetQuoteDepartmentsAsync(CancellationToken cancellationToken = default) =>
        await context.QuoteDepartments.OrderBy(s => s.SortOrder)
            .Select(s => new LookupItemDto(s.Code, s.Label, s.Description, s.Color, s.SortOrder, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<LookupItemDto>> GetDaySlotsAsync(CancellationToken cancellationToken = default) =>
        await context.DaySlots.OrderBy(s => s.SortOrder)
            .Select(s => new LookupItemDto(s.Code, s.Label, s.Description, s.Color, s.SortOrder, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<RefrigerantDto>> GetRefrigerantsAsync(CancellationToken cancellationToken = default) =>
        await context.Refrigerants.OrderBy(r => r.SortOrder).ThenBy(r => r.Code)
            .Select(r => new RefrigerantDto(r.Code, r.Label, r.Gwp, r.SafetyClass, r.SortOrder, r.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<FGasRecordTypeDto>> GetFGasRecordTypesAsync(CancellationToken cancellationToken = default) =>
        await context.FGasRecordTypes.OrderBy(t => t.SortOrder)
            .Select(t => new FGasRecordTypeDto(t.Code, t.Label, t.Movement, t.SortOrder, t.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<IncentiveSchemeDto>> GetIncentiveSchemesAsync(CancellationToken cancellationToken = default) =>
        await context.IncentiveSchemes.OrderBy(s => s.SortOrder).ThenBy(s => s.Label)
            .Select(s => new IncentiveSchemeDto(
                s.Id, s.Code, s.Label, s.Description, s.Kind, s.DefaultAmount, s.Percent, s.AddToPrice, s.ChargeBeforeVat,
                s.IncludeInInvoiceDiscountBasis, s.RequiresVat, s.RequiresConfirmation,
                s.Threshold, s.RateBelowThreshold, s.RateAboveThreshold, s.RoundingStep, s.SortOrder, s.Active))
            .ToListAsync(cancellationToken);

    public async Task<List<ProductDto>> GetProductsAsync(ProductLookupQuery request, CancellationToken cancellationToken = default)
    {
        IQueryable<Product> query = context.Products;
        int limit;
        if (request.Ids is { Count: > 0 } requested)
        {
            var ids = requested.Distinct().Take(ProductLookupQuery.MaxLimit).ToList();
            query = query.Where(p => ids.Contains(p.Id));
            limit = ids.Count;
        }
        else
        {
            query = query.Where(p => p.Active);
            if (!string.IsNullOrWhiteSpace(request.Category))
            {
                query = query.Where(p => p.Category == request.Category);
            }

            if (request.Within is { Count: > 0 } listed)
            {
                var within = listed.Distinct().Take(ProductLookupQuery.MaxLimit).ToList();
                query = query.Where(p => within.Contains(p.Id));
            }

            foreach (var word in (request.Search ?? string.Empty).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(5))
            {
                query = query.Where(p =>
                    p.Brand.ToLower().Contains(word) ||
                    p.Model.ToLower().Contains(word) ||
                    (p.Ean != null && p.Ean.Contains(word)));
            }

            limit = Math.Clamp(request.Limit ?? ProductLookupQuery.DefaultLimit, 1, ProductLookupQuery.MaxLimit);
        }

        return await query.OrderBy(p => p.Brand).ThenBy(p => p.Model).ThenBy(p => p.Id)
            .Take(limit)
            .Select(p => new ProductDto(
                p.Id, p.PriceListId, p.Brand, p.Model, p.Category, p.Ean, p.MaxBtu, p.Power,
                p.Price, p.HydronicPrice, p.IsHydronic, p.PriceNotPrepared, p.PricePrepared, p.RefrigerantGas, p.Wifi, p.Active, p.Stock,
                p.PriceList.DiscountTiers
                    .OrderBy(t => t.TierOrder)
                    .Select(t => new DiscountTierDto(t.TierOrder, t.Percentage))
                    .ToList()))
            .ToListAsync(cancellationToken);
    }
}
