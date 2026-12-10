using Dentology.Application.Branches;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Branches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Branches of the signed-in user's clinic. Everyone reads them; only Admin changes them.</summary>
[ApiController]
[Route("api/branches")]
public sealed class BranchesController(IBranchService branchService) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<BranchDto>> GetAll(CancellationToken cancellationToken)
        => branchService.GetAllAsync(cancellationToken);

    [HttpGet("{id:guid}")]
    public Task<BranchDto> Get(Guid id, CancellationToken cancellationToken)
        => branchService.GetAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<ActionResult<BranchDto>> Create(SaveBranchRequest request, CancellationToken cancellationToken)
    {
        var branch = await branchService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = branch.Id }, branch);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<BranchDto> Update(Guid id, SaveBranchRequest request, CancellationToken cancellationToken)
        => branchService.UpdateAsync(id, request, cancellationToken);

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await branchService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
