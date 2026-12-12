using Dentology.Application.Clinical;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>The procedure catalog. Everyone signed in reads it; only Admin changes it.</summary>
[ApiController]
[Route("api/procedures")]
public sealed class ProceduresController(IProcedureCatalogService catalog) : ControllerBase
{
    /// <summary>Active procedures by code; <c>includeInactive=true</c> adds the others.</summary>
    [HttpGet]
    public Task<IReadOnlyList<ProcedureDto>> Get([FromQuery] bool includeInactive, CancellationToken cancellationToken)
        => catalog.GetAsync(includeInactive, cancellationToken);

    /// <summary>409 <c>procedure_code_taken</c> when the code is in use.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<ActionResult<ProcedureDto>> Create(SaveProcedureRequest request, CancellationToken cancellationToken)
    {
        var procedure = await catalog.CreateAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, procedure);
    }

    /// <summary>Price changes apply to notes saved from now on; saved notes keep their price.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<ProcedureDto> Update(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken)
        => catalog.UpdateAsync(id, request, cancellationToken);
}
