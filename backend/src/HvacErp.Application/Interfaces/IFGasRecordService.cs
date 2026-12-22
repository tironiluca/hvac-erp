using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>F-Gas record use cases (an append-only log on quotes and repairs).</summary>
public interface IFGasRecordService
{
    /// <summary>Records attached to a quote.</summary>
    Task<List<FGasRecordDto>> GetForQuoteAsync(int quoteId, CancellationToken cancellationToken = default);
    /// <summary>Records attached to a repair.</summary>
    Task<List<FGasRecordDto>> GetForRepairAsync(int repairId, CancellationToken cancellationToken = default);
    /// <summary>One page of the register: the records of every quote and repair the caller sees.</summary>
    Task<PagedResult<FGasRegisterItemDto>> ListRegisterAsync(FGasRegisterQuery request, CancellationToken cancellationToken = default);
    /// <summary>The kilograms per gas over the register's filters, except the gas itself; most kilograms first.</summary>
    Task<List<FGasTotalDto>> GetRegisterTotalsAsync(FGasRegisterQuery request, CancellationToken cancellationToken = default);
    /// <summary>Appends a record to exactly one quote or repair.</summary>
    Task<FGasRecordDto> CreateAsync(UpsertFGasRecordRequest request, CancellationToken cancellationToken = default);
    /// <summary>Voids a record made in error: it stays, marked, and no longer counts. <see cref="ConflictException"/> when it already is.</summary>
    Task<FGasRecordDto> VoidAsync(int id, VoidFGasRecordRequest request, CancellationToken cancellationToken = default);
}
