using Dentology.Application.Clinics;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>The signed-in user's clinic.</summary>
[ApiController]
[Route("api/clinic")]
public sealed class ClinicController(IClinicService clinicService) : ControllerBase
{
    [HttpGet]
    public Task<ClinicDto> Get(CancellationToken cancellationToken) => clinicService.GetCurrentAsync(cancellationToken);

    [HttpPut]
    [Authorize(Policy = Permissions.Settings)]
    public Task<ClinicDto> Update(UpdateClinicRequest request, CancellationToken cancellationToken)
        => clinicService.UpdateCurrentAsync(request, cancellationToken);
}
