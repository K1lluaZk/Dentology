using Dentology.Application.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>The clinic's ARS list. Everyone reads it (patient form); only Admin changes it.</summary>
[ApiController]
[Route("api/insurance-providers")]
public sealed class InsuranceProvidersController(IInsuranceProviderService providerService) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<InsuranceProviderDto>> GetAll(CancellationToken cancellationToken)
        => providerService.GetAllAsync(cancellationToken);

    [HttpPost]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<ActionResult<InsuranceProviderDto>> Create(SaveInsuranceProviderRequest request, CancellationToken cancellationToken)
    {
        var provider = await providerService.CreateAsync(request, cancellationToken);
        return Created($"/api/insurance-providers/{provider.Id}", provider);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<InsuranceProviderDto> Update(Guid id, SaveInsuranceProviderRequest request, CancellationToken cancellationToken)
        => providerService.UpdateAsync(id, request, cancellationToken);
}
