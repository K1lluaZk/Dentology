using Dentology.Application.Scheduling;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// Appointments. Every role books, moves and cancels; a dentist only their own (403 not_your_appointment).
/// A taken or blocked slot is a 409 with <c>code</c> and <c>conflictWithId</c>.
/// </summary>
[ApiController]
[Route("api/appointments")]
public sealed class AppointmentsController(IAppointmentService appointmentService) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public Task<AppointmentDto> Get(Guid id, CancellationToken cancellationToken)
        => appointmentService.GetAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentRequest request, CancellationToken cancellationToken)
    {
        var appointment = await appointmentService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = appointment.Id }, appointment);
    }

    [HttpPost("{id:guid}/reschedule")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public Task<AppointmentDto> Reschedule(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken)
        => appointmentService.RescheduleAsync(id, request, cancellationToken);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public Task<AppointmentDto> Cancel(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken)
        => appointmentService.CancelAsync(id, request, cancellationToken);
}
