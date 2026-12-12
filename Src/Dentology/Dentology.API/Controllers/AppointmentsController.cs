using Dentology.Application.Scheduling;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// Appointments. Every role books, moves and changes status; a dentist only their own (403 not_your_appointment).
/// A taken or blocked slot is a 409 with <c>code</c> and <c>conflictWithId</c>; a change the state machine does
/// not allow is a 409 <c>invalid_transition</c>.
/// </summary>
[ApiController]
[Route("api/appointments")]
public sealed class AppointmentsController(IAppointmentService appointmentService, IAppointmentLifecycleService lifecycle) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public Task<AppointmentDto> Get(Guid id, CancellationToken cancellationToken)
        => appointmentService.GetAsync(id, cancellationToken);

    /// <summary>Status changes, oldest first, with who made them.</summary>
    [HttpGet("{id:guid}/history")]
    public Task<IReadOnlyList<AppointmentHistoryDto>> History(Guid id, CancellationToken cancellationToken)
        => lifecycle.GetHistoryAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentRequest request, CancellationToken cancellationToken)
    {
        var appointment = await appointmentService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = appointment.Id }, appointment);
    }

    /// <summary>A patient without an appointment: booked now, straight into the waiting room.</summary>
    [HttpPost("walk-in")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public async Task<ActionResult<AppointmentDto>> WalkIn(WalkInRequest request, CancellationToken cancellationToken)
    {
        var appointment = await appointmentService.WalkInAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = appointment.Id }, appointment);
    }

    [HttpPost("{id:guid}/reschedule")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public Task<AppointmentDto> Reschedule(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken)
        => appointmentService.RescheduleAsync(id, request, cancellationToken);

    /// <summary>Dentist and chair, same time, until treatment starts.</summary>
    [HttpPost("{id:guid}/assign")]
    [Authorize(Policy = Permissions.ScheduleManage)]
    public Task<AppointmentDto> Assign(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken)
        => appointmentService.AssignAsync(id, request, cancellationToken);

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = Permissions.AppointmentStatusChange)]
    public Task<AppointmentDto> Confirm(Guid id, CancellationToken cancellationToken)
        => lifecycle.ConfirmAsync(id, cancellationToken);

    /// <summary>The patient arrived (today's appointments): starts the waiting-room timer.</summary>
    [HttpPost("{id:guid}/check-in")]
    [Authorize(Policy = Permissions.AppointmentStatusChange)]
    public Task<AppointmentDto> CheckIn(Guid id, CancellationToken cancellationToken)
        => lifecycle.CheckInAsync(id, cancellationToken);

    /// <summary>The dentist takes the patient; needs a dentist and a chair (400 assignment_required).</summary>
    [HttpPost("{id:guid}/start-treatment")]
    [Authorize(Policy = Permissions.AppointmentStatusChange)]
    public Task<AppointmentDto> StartTreatment(Guid id, CancellationToken cancellationToken)
        => lifecycle.StartTreatmentAsync(id, cancellationToken);

    [HttpPost("{id:guid}/no-show")]
    [Authorize(Policy = Permissions.AppointmentStatusChange)]
    public Task<AppointmentDto> NoShow(Guid id, NoShowRequest request, CancellationToken cancellationToken)
        => lifecycle.MarkNoShowAsync(id, request, cancellationToken);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.AppointmentStatusChange)]
    public Task<AppointmentDto> Cancel(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken)
        => lifecycle.CancelAsync(id, request, cancellationToken);
}
