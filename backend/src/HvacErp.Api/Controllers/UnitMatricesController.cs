using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// Which indoor units each outdoor one takes (<c>/api/admin/unit-matrices</c>), as its manufacturer publishes it. Admin of
/// the current tenant only; the quote wizard reads one through <c>/api/lookups/products/{id}/matrix</c>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin/unit-matrices")]
public class UnitMatricesController(IUnitMatrixService matrices) : ControllerBase
{
    /// <summary>The outdoor units that have a matrix, by brand and model.</summary>
    [HttpGet]
    public async Task<ActionResult<List<UnitMatrixListItemDto>>> List(CancellationToken cancellationToken) =>
        Ok(await matrices.ListAsync(cancellationToken));

    /// <summary>
    /// Sets what the outdoor unit <paramref name="productId"/> takes, replacing what was entered before. From then on a
    /// quote with other units can be neither saved nor confirmed; confirmed quotes stay as they are. 400 without indoor
    /// units, for one that is not an indoor unit or has no size while there are combinations, for more than 200 units or
    /// 1000 combinations, and for a unit or combination given twice.
    /// </summary>
    [HttpPut("{productId:int}")]
    public async Task<ActionResult<UnitMatrixDto>> Update(int productId, UpdateUnitMatrixRequest request, CancellationToken cancellationToken) =>
        Ok(await matrices.UpdateAsync(productId, request, cancellationToken));

    /// <summary>Removes an outdoor unit's matrix: quotes are checked on refrigerant and power again.</summary>
    [HttpDelete("{productId:int}")]
    public async Task<IActionResult> Delete(int productId, CancellationToken cancellationToken)
    {
        await matrices.DeleteAsync(productId, cancellationToken);
        return NoContent();
    }
}
