using Dentology.Client.Features.Schedule;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Tests.Features.Schedule;

/// <summary>Scheduling API that answers with <see cref="Agenda"/> and records every change.</summary>
internal sealed class FakeSchedulingApi : ISchedulingApi
{
    public static readonly DateOnly Monday = new(2026, 12, 14);
    public static readonly Guid BranchId = Guid.NewGuid();
    public static readonly Guid Chair1 = Guid.NewGuid();
    public static readonly Guid Chair2 = Guid.NewGuid();
    public static readonly Guid Carlos = Guid.NewGuid();
    public static readonly Guid Ana = Guid.NewGuid();

    public AgendaDto Agenda { get; set; } = Day(
        [
            Appointment("Camila Vargas", Carlos, Chair1, 8, 60),
            Appointment("Luis Ramírez", Ana, Chair2, 10, 30),
            Appointment("Ana López", Ana, Chair2, 12, 60, "Cancelled") with { CancellationReason = "Viaje" },
        ],
        [new BlockedSlotDto(Guid.NewGuid(), BranchId, Chair1, null, At(12), At(13), "Mantenimiento")]);

    public List<DateOnly?> AgendaRequests { get; } = [];

    public List<(Guid Id, RescheduleAppointmentRequest Request)> Reschedules { get; } = [];

    public List<(Guid Id, CancelAppointmentRequest Request)> Cancels { get; } = [];

    public List<CreateBlockedSlotRequest> Blocks { get; } = [];

    /// <summary>Lifecycle calls in order: ("check-in", id), ("no-show", id) …</summary>
    public List<(string Action, Guid Id)> StatusChanges { get; } = [];

    public List<NoShowRequest> NoShows { get; } = [];

    public List<WalkInRequest> WalkIns { get; } = [];

    public List<(Guid Id, AssignAppointmentRequest Request)> Assigns { get; } = [];

    /// <summary>Answer for the next lifecycle call, when set.</summary>
    public ApiError? ActionError { get; set; }

    public List<AppointmentHistoryDto> History { get; set; } = [];

    public ApiError? RescheduleError { get; set; }

    public ApiError? SaveHoursError { get; set; }

    public List<SaveChairRequest> SavedChairs { get; } = [];

    public List<(Guid DentistId, SaveWorkingPeriodsRequest Request)> SavedHours { get; } = [];

    public static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    public static AppointmentDto Appointment(string patient, Guid dentistId, Guid? chairId, int hour, int minutes, string status = "Scheduled")
        => new(
            Guid.NewGuid(),
            "CT-0001",
            Guid.NewGuid(),
            patient,
            "HC-0001",
            "809-555-0118",
            0,
            BranchId,
            dentistId,
            dentistId == Carlos ? "Dr. Carlos Méndez" : "Dra. Ana Gómez",
            chairId,
            chairId == Chair1 ? "Sillón 01" : chairId == Chair2 ? "Sillón 02" : null,
            At(hour),
            At(hour).AddMinutes(minutes),
            "Limpieza",
            status,
            null);

    public static AgendaDto Day(IReadOnlyList<AppointmentDto> appointments, IReadOnlyList<BlockedSlotDto> blocks) => new(
        Monday,
        BranchId,
        At(11, 30),
        [new BranchOptionDto(BranchId, "Sede principal")],
        [new ChairDto(Chair1, BranchId, "Sillón 01", 1, true), new ChairDto(Chair2, BranchId, "Sillón 02", 2, true)],
        [new AgendaDentistDto(Carlos, "Dr. Carlos Méndez", []), new AgendaDentistDto(Ana, "Dra. Ana Gómez", [])],
        appointments,
        blocks);

    public Task<ApiResult<AgendaDto>> GetAgendaAsync(DateOnly? date, Guid? branchId, CancellationToken cancellationToken = default)
    {
        AgendaRequests.Add(date);
        return Task.FromResult(ApiResult.Ok(date is { } day ? Agenda with { Date = day } : Agenda));
    }

    public Task<ApiResult<AppointmentDto>> GetAppointmentAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Agenda.Appointments.FirstOrDefault(a => a.Id == id) is { } appointment
            ? ApiResult.Ok(appointment)
            : ApiResult.Fail<AppointmentDto>(new ApiError(System.Net.HttpStatusCode.NotFound, "not_found", new Dictionary<string, System.Text.Json.JsonElement>())));

    public Task<ApiResult<AppointmentDto>> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Appointment("Nuevo", request.DentistId, request.ChairId, request.Start.Hour, request.DurationMinutes)));

    public Task<ApiResult<AppointmentDto>> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        Reschedules.Add((id, request));
        var current = Agenda.Appointments.Single(a => a.Id == id);
        return Task.FromResult(RescheduleError is { } error
            ? ApiResult.Fail<AppointmentDto>(error)
            : ApiResult.Ok(current with { Start = request.Start, End = request.Start.AddMinutes(request.DurationMinutes), ChairId = request.ChairId }));
    }

    public Task<ApiResult<AppointmentDto>> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        Cancels.Add((id, request));
        var current = Agenda.Appointments.Single(a => a.Id == id);
        return Task.FromResult(ApiResult.Ok(current with { Status = "Cancelled", CancellationReason = request.Reason }));
    }

    public Task<ApiResult<AppointmentDto>> ConfirmAsync(Guid id, CancellationToken cancellationToken = default)
        => Change("confirm", id, a => a with { Status = "Confirmed" });

    public Task<ApiResult<AppointmentDto>> CheckInAsync(Guid id, CancellationToken cancellationToken = default)
        => Change("check-in", id, a => a with { Status = "InWaitingRoom", CheckedInAt = Agenda.Now });

    public Task<ApiResult<AppointmentDto>> StartTreatmentAsync(Guid id, CancellationToken cancellationToken = default)
        => Change("start-treatment", id, a => a with { Status = "InTreatment", TreatmentStartedAt = Agenda.Now });

    public Task<ApiResult<AppointmentDto>> MarkNoShowAsync(Guid id, NoShowRequest request, CancellationToken cancellationToken = default)
    {
        NoShows.Add(request);
        return Change("no-show", id, a => a with { Status = "NoShow", NoShowReason = request.Reason });
    }

    public Task<ApiResult<AppointmentDto>> WalkInAsync(WalkInRequest request, CancellationToken cancellationToken = default)
    {
        WalkIns.Add(request);
        var start = Agenda.Now;
        var walkIn = Appointment("Sin cita", request.DentistId ?? Guid.Empty, request.ChairId, start.Hour, request.DurationMinutes, "InWaitingRoom") with
        {
            DentistId = request.DentistId,
            DentistName = null,
            IsWalkIn = true,
            CheckedInAt = start,
        };
        return Task.FromResult(ActionError is { } error ? ApiResult.Fail<AppointmentDto>(error) : ApiResult.Ok(walkIn));
    }

    public Task<ApiResult<AppointmentDto>> AssignAsync(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        Assigns.Add((id, request));
        return Change("assign", id, a => a with { DentistId = request.DentistId, ChairId = request.ChairId });
    }

    public Task<ApiResult<List<AppointmentHistoryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(History));

    public Task<ApiResult<BlockedSlotDto>> BlockAsync(CreateBlockedSlotRequest request, CancellationToken cancellationToken = default)
    {
        Blocks.Add(request);
        return Task.FromResult(ApiResult.Ok(new BlockedSlotDto(Guid.NewGuid(), request.BranchId, request.ChairId, request.DentistId, request.Start, request.End, request.Reason)));
    }

    public Task<ApiResult<bool>> UnblockAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(ApiResult.Ok(true));

    public Task<ApiResult<List<ChairDto>>> GetChairsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Agenda.Chairs.ToList()));

    public Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(new List<BranchDto> { new(BranchId, "Sede principal", null, null, "America/Santo_Domingo") }));

    public Task<ApiResult<ChairDto>> CreateChairAsync(SaveChairRequest request, CancellationToken cancellationToken = default)
    {
        SavedChairs.Add(request);
        return Task.FromResult(ApiResult.Ok(new ChairDto(Guid.NewGuid(), request.BranchId, request.Name, request.SortOrder, request.IsActive)));
    }

    public Task<ApiResult<ChairDto>> UpdateChairAsync(Guid id, SaveChairRequest request, CancellationToken cancellationToken = default)
    {
        SavedChairs.Add(request);
        return Task.FromResult(ApiResult.Ok(new ChairDto(id, BranchId, request.Name, request.SortOrder, request.IsActive)));
    }

    public Task<ApiResult<List<DentistDto>>> GetDentistsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Agenda.Dentists.Select(d => new DentistDto(d.Id, d.FullName, true, d.WorkingPeriods)).ToList()));

    public Task<ApiResult<DentistDto>> SaveWorkingPeriodsAsync(Guid dentistId, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken = default)
    {
        SavedHours.Add((dentistId, request));
        return Task.FromResult(SaveHoursError is { } error
            ? ApiResult.Fail<DentistDto>(error)
            : ApiResult.Ok(new DentistDto(dentistId, "Dr. Carlos Méndez", true, request.Periods)));
    }

    private Task<ApiResult<AppointmentDto>> Change(string action, Guid id, Func<AppointmentDto, AppointmentDto> change)
    {
        StatusChanges.Add((action, id));
        if (ActionError is { } error)
        {
            return Task.FromResult(ApiResult.Fail<AppointmentDto>(error));
        }

        var changed = change(Agenda.Appointments.Single(a => a.Id == id));
        Agenda = Agenda with { Appointments = [.. Agenda.Appointments.Select(a => a.Id == id ? changed : a)] };
        return Task.FromResult(ApiResult.Ok(changed));
    }
}
