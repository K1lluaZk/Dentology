using Dentology.Application.Scheduling;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Chairs and dentists' weekly hours. Everyone reads; only Admin changes them.</summary>
[ApiController]
public sealed class ScheduleSetupController(IScheduleSetupService setupService) : ControllerBase
{
    [HttpGet("api/chairs")]
    public Task<IReadOnlyList<ChairDto>> GetChairs([FromQuery] Guid? branchId, CancellationToken cancellationToken)
        => setupService.GetChairsAsync(branchId, cancellationToken);

    [HttpPost("api/chairs")]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<ActionResult<ChairDto>> CreateChair(SaveChairRequest request, CancellationToken cancellationToken)
    {
        var chair = await setupService.CreateChairAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, chair);
    }

    [HttpPut("api/chairs/{id:guid}")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<ChairDto> UpdateChair(Guid id, SaveChairRequest request, CancellationToken cancellationToken)
        => setupService.UpdateChairAsync(id, request, cancellationToken);

    [HttpGet("api/dentists")]
    public Task<IReadOnlyList<DentistDto>> GetDentists(CancellationToken cancellationToken)
        => setupService.GetDentistsAsync(cancellationToken);

    /// <summary>Replaces the dentist's whole week.</summary>
    [HttpPut("api/dentists/{id:guid}/working-periods")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<DentistDto> SaveWorkingPeriods(Guid id, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken)
        => setupService.SaveWorkingPeriodsAsync(id, request, cancellationToken);
}
