using Dentology.Application.Scheduling;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>The agenda: one day of one branch, and the blocked slots on it. Times are the branch's local time.</summary>
[ApiController]
public sealed class AgendaController(IAgendaService agendaService) : ControllerBase
{
    /// <summary>Defaults: today in the branch, and the user's branch (or the first one).</summary>
    [HttpGet("api/agenda")]
    public Task<AgendaDto> GetDay([FromQuery] DateOnly? date, [FromQuery] Guid? branchId, CancellationToken cancellationToken)
        => agendaService.GetDayAsync(date, branchId, cancellationToken);

    /// <summary>Blocks a chair, a dentist or the whole branch. 409 when an active appointment is in the way.</summary>
    [HttpPost("api/blocked-slots")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public async Task<ActionResult<BlockedSlotDto>> Block(CreateBlockedSlotRequest request, CancellationToken cancellationToken)
    {
        var block = await agendaService.BlockAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, block);
    }

    [HttpDelete("api/blocked-slots/{id:guid}")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken)
    {
        await agendaService.UnblockAsync(id, cancellationToken);
        return NoContent();
    }
}
