using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IFGasRecordService"/> over EF Core.</summary>
public class FGasRecordService(IAppDbContext context, ICurrentUser currentUser, TimeProvider time) : IFGasRecordService
{
    private const int MaxReasonLength = 500;

    // Built per instance: the store name is read through this request's context. A record has exactly one
    // parent (a database check), so the client is the quote's or else the repair's.
    private ListSort<FGasRecord> RegisterSort => new ListSort<FGasRecord>(f => f.Id, "recordedAt", defaultDescending: true)
        .Add("recordedAt", f => f.RecordedAt)
        .Add("client", f => f.Quote != null ? f.Quote.Client.FullName : f.Repair!.Client.FullName)
        .Add("gas", f => f.RefrigerantCode ?? f.GasType.ToUpper())
        .Add("kilograms", f => f.KilogramsOfGas)
        .Add("co2", f => f.Co2EquivalentTonnes)
        .Add("store", f => context.Stores.Where(s => s.Id == f.StoreId).Select(s => s.Name).FirstOrDefault());

    public async Task<PagedResult<FGasRegisterItemDto>> ListRegisterAsync(FGasRegisterQuery request, CancellationToken cancellationToken = default)
    {
        var query = Matching(request);
        if (Gas(request) is { } gas)
        {
            query = query.Where(f => (f.RefrigerantCode ?? f.GasType).ToUpper() == gas);
        }

        if (request.Voided is { } voided)
        {
            query = query.Where(f => f.Void != null == voided);
        }

        return await query.ToPageAsync(request, RegisterSort, f => new FGasRegisterItemDto(
            f.Id, f.StoreId, context.Stores.Where(s => s.Id == f.StoreId).Select(s => s.Name).FirstOrDefault() ?? "",
            f.RecordedAt,
            f.Quote != null ? f.Quote.ClientId : f.Repair!.ClientId,
            f.Quote != null ? f.Quote.Client.FullName : f.Repair!.Client.FullName,
            f.QuoteId, f.RepairId,
            f.Quote != null
                ? QuoteMappingExtensions.DisplayNumber(f.Quote.Number, f.Quote.Version, f.Quote.Revision)
                : "#" + f.RepairId,
            f.RefrigerantCode ?? f.GasType,
            f.Type ?? (f.IsRefill ? FGasRecordTypeCodes.TopUp : FGasRecordTypeCodes.InitialCharge),
            f.KilogramsOfGas, f.Co2EquivalentTonnes, f.LeakFound, f.HasExtraCharge,
            new FGasSignatureDto(f.TechnicianId, f.Technician == null ? null : f.Technician.Name, f.TechnicianCertificate, f.CompanyCertificate),
            f.Void == null ? null : new FGasVoidDto(f.Void.VoidedAt, f.Void.VoidedBy, f.Void.Reason)), cancellationToken);
    }

    public async Task<List<FGasTotalDto>> GetRegisterTotalsAsync(FGasRegisterQuery request, CancellationToken cancellationToken = default)
    {
        var recoveries = await context.FGasRecordTypes.Where(t => t.Movement == FGasMovements.Recovery)
            .Select(t => t.Code).ToListAsync(cancellationToken);
        var totals = await Matching(request).Where(f => f.Void == null)
            .GroupBy(f => f.RefrigerantCode ?? f.GasType.ToUpper())
            .Select(g => new
            {
                Gas = g.Key, Records = g.Count(),
                Kilograms = g.Sum(f => f.Type != null && recoveries.Contains(f.Type) ? 0m : f.KilogramsOfGas),
                Refills = g.Sum(f => f.IsRefill ? f.KilogramsOfGas : 0m),
                Recovered = g.Sum(f => f.Type != null && recoveries.Contains(f.Type) ? f.KilogramsOfGas : 0m),
                Co2 = g.Sum(f => f.Type != null && recoveries.Contains(f.Type) ? 0m : f.Co2EquivalentTonnes),
                Unknown = g.Count(f => f.Co2EquivalentTonnes == null),
            })
            .ToListAsync(cancellationToken);

        return totals
            .OrderByDescending(t => t.Kilograms).ThenBy(t => t.Gas, StringComparer.Ordinal)
            .Select(t => new FGasTotalDto(
                t.Gas, t.Records, t.Kilograms, t.Refills, t.Recovered, t.Unknown == t.Records ? null : t.Co2))
            .ToList();
    }

    /// <summary>The records matching every filter except the gas and whether they are voided.</summary>
    private IQueryable<FGasRecord> Matching(FGasRegisterQuery request)
    {
        var query = context.FGasRecords.AsQueryable();

        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var number = int.TryParse(search.TrimStart('#'), out var parsed) ? parsed : (int?)null;
            query = query.Where(f =>
                f.GasType.ToLower().Contains(term) ||
                (f.Quote != null && (f.Quote.Number == number ||
                    f.Quote.Client.FullName.ToLower().Contains(term) || f.Quote.Client.Code.ToLower().Contains(term))) ||
                (f.Repair != null && (f.RepairId == number ||
                    f.Repair.Client.FullName.ToLower().Contains(term) || f.Repair.Client.Code.ToLower().Contains(term))));
        }

        if (request.From is { } from)
        {
            query = query.Where(f => f.RecordedAt >= from);
        }

        if (request.To is { } to)
        {
            query = query.Where(f => f.RecordedAt < to);
        }

        if (!string.IsNullOrWhiteSpace(request.Type))
        {
            var type = request.Type.Trim();
            query = query.Where(f => (f.Type ?? (f.IsRefill ? FGasRecordTypeCodes.TopUp : FGasRecordTypeCodes.InitialCharge)) == type);
        }

        if (request.TechnicianId is { } technicianId)
        {
            query = query.Where(f => f.TechnicianId == technicianId);
        }

        // Narrows within the stores the tenancy filter already allows; it can never reach another store.
        if (request.StoreId is { } storeId)
        {
            query = query.Where(f => f.StoreId == storeId);
        }

        return query;
    }

    private static string? Gas(FGasRegisterQuery request) =>
        string.IsNullOrWhiteSpace(request.GasType) ? null : request.GasType.Trim().ToUpperInvariant();

    public Task<List<FGasRecordDto>> GetForQuoteAsync(int quoteId, CancellationToken cancellationToken = default) =>
        ListAsync(context.FGasRecords.Where(f => f.QuoteId == quoteId), cancellationToken);

    public Task<List<FGasRecordDto>> GetForRepairAsync(int repairId, CancellationToken cancellationToken = default) =>
        ListAsync(context.FGasRecords.Where(f => f.RepairId == repairId), cancellationToken);

    private static async Task<List<FGasRecordDto>> ListAsync(IQueryable<FGasRecord> records, CancellationToken cancellationToken) =>
        (await records.Include(f => f.Void).Include(f => f.Technician).OrderByDescending(f => f.RecordedAt).ToListAsync(cancellationToken))
            .Select(ToDto).ToList();

    public async Task<FGasRecordDto> CreateAsync(UpsertFGasRecordRequest request, CancellationToken cancellationToken = default)
    {
        if (request.QuoteId is null == request.RepairId is null)
        {
            throw new BusinessRuleException("An F-Gas record must be linked to exactly one of a quote or a repair.");
        }

        // A record lives in the store of the quote or repair it documents.
        var storeId = 0;
        if (request.QuoteId is { } quoteId)
        {
            storeId = (await context.Quotes.FirstOrDefaultAsync(q => q.Id == quoteId, cancellationToken)
                ?? throw new NotFoundException(nameof(Quote), quoteId)).StoreId;
        }

        if (request.RepairId is { } repairId)
        {
            storeId = (await context.Repairs.FirstOrDefaultAsync(r => r.Id == repairId, cancellationToken)
                ?? throw new NotFoundException(nameof(Repair), repairId)).StoreId;
        }

        var refrigerant = await RefrigerantAsync(request.GasType, cancellationToken);
        var type = await TypeAsync(request, cancellationToken);
        await context.EnsureOfferedInstallerAsync(request.TechnicianId, null, storeId, cancellationToken);
        var technician = request.TechnicianId is { } technicianId
            ? await context.Installers.FirstAsync(i => i.Id == technicianId, cancellationToken)
            : null;
        var tenantId = context.Tenant.RequireTenantId();
        var company = await context.Tenants.FirstAsync(t => t.Id == tenantId, cancellationToken);

        var record = new FGasRecord
        {
            StoreId = storeId,
            QuoteId = request.QuoteId,
            RepairId = request.RepairId,
            GasType = refrigerant.Code,
            RefrigerantCode = refrigerant.Code,
            Type = type.Code,
            KilogramsOfGas = request.KilogramsOfGas,
            Co2EquivalentTonnes = Math.Round(request.KilogramsOfGas * refrigerant.Gwp / 1000m, 4, MidpointRounding.AwayFromZero),
            LeakFound = request.LeakFound,
            Technician = technician,
            TechnicianCertificate = Valid(technician?.FGasCertificateNumber, technician?.FGasCertificateExpiresOn),
            CompanyCertificate = Valid(company.FGasCertificateNumber, company.FGasCertificateExpiresOn),
            IsRefill = type.Code == FGasRecordTypeCodes.TopUp,
            HasExtraCharge = request.HasExtraCharge,
        };

        context.FGasRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);

        return ToDto(record);
    }

    /// <summary>The offered refrigerant a designation names, however it is written.</summary>
    private async Task<Refrigerant> RefrigerantAsync(string? gas, CancellationToken cancellationToken)
    {
        var designation = Refrigerants.Normalize(gas ?? string.Empty).ToUpperInvariant();
        return await context.Refrigerants.FirstOrDefaultAsync(r => r.Active && r.Code.ToUpper() == designation, cancellationToken)
            ?? throw new BusinessRuleException($"'{gas?.Trim()}' is not a refrigerant of the list. A platform administrator can add it.");
    }

    /// <summary>The type of the record, once its kilograms and its leak check's result fit it.</summary>
    private async Task<FGasRecordType> TypeAsync(UpsertFGasRecordRequest request, CancellationToken cancellationToken)
    {
        var type = await context.FGasRecordTypes.FirstOrDefaultAsync(t => t.Active && t.Code == request.Type, cancellationToken)
            ?? throw new BusinessRuleException($"'{request.Type}' is not a type of F-Gas record.");

        var fits = type.Movement switch
        {
            FGasMovements.Charge => request.KilogramsOfGas > 0,
            FGasMovements.Recovery => request.KilogramsOfGas >= 0, // a circuit found empty
            _ => request.KilogramsOfGas == 0,
        };
        if (!fits)
        {
            throw new BusinessRuleException(type.Movement switch
            {
                FGasMovements.Charge => "Say how many kilograms were put in.",
                FGasMovements.Recovery => "The kilograms recovered cannot be negative.",
                _ => $"A record of type '{type.Label}' has no kilograms: record a gas put in or taken out on its own.",
            });
        }

        if (type.Code == FGasRecordTypeCodes.LeakCheck != request.LeakFound is not null)
        {
            throw new BusinessRuleException("Say whether the check found a leak, and only for a leak check.");
        }

        return type;
    }

    /// <summary>A certificate, unless it had expired by today: its last day counts.</summary>
    private string? Valid(string? certificate, DateTime? expiresOn) =>
        expiresOn is { } last && time.GetUtcNow().UtcDateTime >= last.AddDays(1) ? null : certificate;

    public async Task<FGasRecordDto> VoidAsync(int id, VoidFGasRecordRequest request, CancellationToken cancellationToken = default)
    {
        var record = await context.FGasRecords.Include(f => f.Void).Include(f => f.Technician).FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(FGasRecord), id);
        if (record.Void is not null)
        {
            throw new ConflictException("This F-Gas record is already voided.");
        }

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > MaxReasonLength)
        {
            throw new BusinessRuleException($"Say why the record is voided, in {MaxReasonLength} characters at most.");
        }

        // Added on its own: the record itself is not touched.
        context.FGasRecordVoids.Add(new FGasRecordVoid
        {
            FGasRecord = record, Reason = reason, VoidedBy = currentUser.Name,
        });
        await context.SaveChangesAsync(cancellationToken);

        return ToDto(record);
    }

    private static FGasRecordDto ToDto(FGasRecord f) =>
        new(f.Id, f.QuoteId, f.RepairId, f.RefrigerantCode ?? f.GasType, TypeOf(f), f.KilogramsOfGas, f.Co2EquivalentTonnes, f.LeakFound,
            f.HasExtraCharge, f.RecordedAt,
            new FGasSignatureDto(f.TechnicianId, f.Technician?.Name, f.TechnicianCertificate, f.CompanyCertificate),
            f.Void is null ? null : new FGasVoidDto(f.Void.VoidedAt, f.Void.VoidedBy, f.Void.Reason));

    /// <summary>The type of a record: one written by the release before the types says only whether it was a refill.</summary>
    internal static string TypeOf(FGasRecord f) =>
        f.Type ?? (f.IsRefill ? FGasRecordTypeCodes.TopUp : FGasRecordTypeCodes.InitialCharge);
}
