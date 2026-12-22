using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// The company's own reference lists — installers, sales operators, client sources — kept by its
/// Admin. An entry a record names is retired (<c>Active</c> false), never deleted: deleting one would
/// blank it on those records.
/// </summary>
public interface IReferenceListService
{
    /// <summary>A page of installers: sort <c>name</c> (default), <c>crew</c>, <c>department</c>, <c>store</c>; search name, e-mail, mobile.</summary>
    Task<PagedResult<InstallerDto>> ListInstallersAsync(InstallerListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds an installer. 404 for an unknown store, 409 when the name is taken.</summary>
    Task<InstallerDto> CreateInstallerAsync(UpsertInstallerRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits an installer. 404 for an unknown store, 409 when the name is taken.</summary>
    Task<InstallerDto> UpdateInstallerAsync(int id, UpsertInstallerRequest request, CancellationToken cancellationToken = default);
    /// <summary>Sets only the crew, preserving any other edits to the installer.</summary>
    Task<InstallerDto> SetInstallerCrewAsync(int id, int? crew, CancellationToken cancellationToken = default);
    /// <summary>Deletes an installer no record names; 409 otherwise (retire them instead).</summary>
    Task DeleteInstallerAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of operators: sort <c>name</c> (default), <c>code</c>; search name, code, e-mail.</summary>
    Task<PagedResult<OperatorDto>> ListOperatorsAsync(ReferenceListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds an operator. 409 when the code is taken.</summary>
    Task<OperatorDto> CreateOperatorAsync(UpsertOperatorRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits an operator. 409 when the code is taken.</summary>
    Task<OperatorDto> UpdateOperatorAsync(int id, UpsertOperatorRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes an operator no quote names; 409 otherwise (retire them instead).</summary>
    Task DeleteOperatorAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of client sources: sort <c>description</c> (default); search the description.</summary>
    Task<PagedResult<ClientSourceDto>> ListClientSourcesAsync(ReferenceListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds a client source. 409 when the description is taken.</summary>
    Task<ClientSourceDto> CreateClientSourceAsync(UpsertClientSourceRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits a client source. 409 when the description is taken.</summary>
    Task<ClientSourceDto> UpdateClientSourceAsync(int id, UpsertClientSourceRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes a client source no client names; 409 otherwise (retire it instead).</summary>
    Task DeleteClientSourceAsync(int id, CancellationToken cancellationToken = default);
}
