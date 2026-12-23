using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Read-only aggregates for the home dashboard.</summary>
public interface IDashboardService
{
    /// <summary>
    /// Builds the dashboard. <paramref name="weekStart"/> is the first calendar day of the week to list
    /// installations for (the SPA sends its local Monday as a date-only value); null means the
    /// current UTC week starting Monday. <paramref name="today"/> is the caller's calendar day, for the
    /// follow-ups that are due; null means today in UTC.
    /// </summary>
    Task<DashboardDto> GetAsync(DateTime? weekStart, DateTime? today = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// How much needs someone to step in, by kind (<see cref="Common.Attention"/>), in the caller's stores, on their calendar
    /// day <paramref name="today"/> (null: today in UTC). Only kinds the caller can act on, those with none included: Sales
    /// and Admin, and for the orders to the ERP only an Admin while the module is on.
    /// </summary>
    Task<List<AttentionDto>> GetAttentionAsync(DateTime? today = null, CancellationToken cancellationToken = default);
}
