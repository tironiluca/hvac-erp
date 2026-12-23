using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Repair / revision use cases.</summary>
public interface IRepairService
{
    /// <summary>One page of repairs, searched, filtered and sorted in the database (newest first by default).</summary>
    Task<PagedResult<RepairListItemDto>> ListAsync(RepairListQuery request, CancellationToken cancellationToken = default);
    /// <summary>Gets the full repair.</summary>
    Task<RepairDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Creates a repair or revision, snapshotting service-item prices.</summary>
    Task<RepairDetailDto> CreateAsync(UpsertRepairRequest request, CancellationToken cancellationToken = default);
    /// <summary>Replaces the repair's content and service lines.</summary>
    Task<RepairDetailDto> UpdateAsync(int id, UpsertRepairRequest request, CancellationToken cancellationToken = default);
    /// <summary>Sets the status and appends a stamped history event.</summary>
    Task ChangeStatusAsync(int id, ChangeRepairStatusRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Moves every listed repair to one active status in one save, a stamped history event for each that changes;
    /// all or nothing (404 when any is not visible to the caller, 400 for an unknown or retired status).
    /// </summary>
    Task<BulkStatusChangeResult> ChangeStatusesAsync(ChangeRepairStatusesRequest request, CancellationToken cancellationToken = default);
    /// <summary>Books an appointment for the repair; refused when its installer is taken that whole day, unless the request accepts it.</summary>
    Task<RepairScheduleEntryDto> AddScheduleEntryAsync(int id, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken = default);
    /// <summary>Changes the day, installer and notes of one of the repair's appointments, under the same rule.</summary>
    Task<RepairScheduleEntryDto> UpdateScheduleEntryAsync(int id, int entryId, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Moves a visit from the calendar: its day and its installer, under the same rule, unless someone else changed it
    /// first. It takes no time band and at most one installer.
    /// </summary>
    Task RescheduleVisitAsync(int visitId, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);
    /// <summary>Removes one of the repair's appointments.</summary>
    Task DeleteScheduleEntryAsync(int id, int entryId, CancellationToken cancellationToken = default);
    /// <summary>Deletes a repair with its service lines, appointments, status history and F-Gas records.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
