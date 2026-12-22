using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The company's reference lists — installers, sales operators, client sources — for its Admin
/// (<c>/api/admin/…</c>). Lists are paged; an entry a record names is retired (<c>active</c> false)
/// rather than deleted. The pickers read the same lists through <c>/api/lookups</c>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin")]
public class ReferenceListsController(IReferenceListService lists) : ControllerBase
{
    /// <summary>A page of installers: sort <c>name</c> (default), <c>crew</c>, <c>department</c>, <c>store</c>; filter <c>active</c>, <c>storeId</c> (who works for that store); search name, e-mail, mobile.</summary>
    [HttpGet("installers")]
    public async Task<ActionResult<PagedResult<InstallerDto>>> ListInstallers([FromQuery] InstallerListQuery query, CancellationToken cancellationToken) =>
        Ok(await lists.ListInstallersAsync(query, cancellationToken));

    /// <summary>Adds an installer, for one store or for every store. 409 when the name is taken.</summary>
    [HttpPost("installers")]
    public async Task<ActionResult<InstallerDto>> CreateInstaller(UpsertInstallerRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.CreateInstallerAsync(request, cancellationToken));

    /// <summary>
    /// Edits an installer, or retires them (<c>active</c> false). A change of store applies to new
    /// assignments: the records that name them keep them. 409 when the name is taken.
    /// </summary>
    [HttpPut("installers/{id:int}")]
    public async Task<ActionResult<InstallerDto>> UpdateInstaller(int id, UpsertInstallerRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.UpdateInstallerAsync(id, request, cancellationToken));

    /// <summary>Moves an installer to crew 1–99, or unassigns them when crew is null.</summary>
    [HttpPut("installers/{id:int}/crew")]
    public async Task<ActionResult<InstallerDto>> SetInstallerCrew(int id, SetInstallerCrewRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.SetInstallerCrewAsync(id, request.Crew, cancellationToken));

    /// <summary>Deletes an installer no repair visit, installation or member names; 409 otherwise.</summary>
    [HttpDelete("installers/{id:int}")]
    public async Task<IActionResult> DeleteInstaller(int id, CancellationToken cancellationToken)
    {
        await lists.DeleteInstallerAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of sales operators: sort <c>name</c> (default), <c>code</c>; filter <c>active</c>; search name, code, e-mail.</summary>
    [HttpGet("operators")]
    public async Task<ActionResult<PagedResult<OperatorDto>>> ListOperators([FromQuery] ReferenceListQuery query, CancellationToken cancellationToken) =>
        Ok(await lists.ListOperatorsAsync(query, cancellationToken));

    /// <summary>Adds a sales operator. 409 when the code is taken.</summary>
    [HttpPost("operators")]
    public async Task<ActionResult<OperatorDto>> CreateOperator(UpsertOperatorRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.CreateOperatorAsync(request, cancellationToken));

    /// <summary>Edits a sales operator, or retires them (<c>active</c> false). 409 when the code is taken.</summary>
    [HttpPut("operators/{id:int}")]
    public async Task<ActionResult<OperatorDto>> UpdateOperator(int id, UpsertOperatorRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.UpdateOperatorAsync(id, request, cancellationToken));

    /// <summary>Deletes a sales operator no quote names; 409 otherwise.</summary>
    [HttpDelete("operators/{id:int}")]
    public async Task<IActionResult> DeleteOperator(int id, CancellationToken cancellationToken)
    {
        await lists.DeleteOperatorAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of client sources: sort <c>description</c> (default); filter <c>active</c>; search the description.</summary>
    [HttpGet("client-sources")]
    public async Task<ActionResult<PagedResult<ClientSourceDto>>> ListClientSources([FromQuery] ReferenceListQuery query, CancellationToken cancellationToken) =>
        Ok(await lists.ListClientSourcesAsync(query, cancellationToken));

    /// <summary>Adds a client source. 409 when the description is taken.</summary>
    [HttpPost("client-sources")]
    public async Task<ActionResult<ClientSourceDto>> CreateClientSource(UpsertClientSourceRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.CreateClientSourceAsync(request, cancellationToken));

    /// <summary>Edits a client source, or retires it (<c>active</c> false). 409 when the description is taken.</summary>
    [HttpPut("client-sources/{id:int}")]
    public async Task<ActionResult<ClientSourceDto>> UpdateClientSource(int id, UpsertClientSourceRequest request, CancellationToken cancellationToken) =>
        Ok(await lists.UpdateClientSourceAsync(id, request, cancellationToken));

    /// <summary>Deletes a client source no client names; 409 otherwise.</summary>
    [HttpDelete("client-sources/{id:int}")]
    public async Task<IActionResult> DeleteClientSource(int id, CancellationToken cancellationToken)
    {
        await lists.DeleteClientSourceAsync(id, cancellationToken);
        return NoContent();
    }
}
