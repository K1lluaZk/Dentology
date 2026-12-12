using System.Globalization;
using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Features.Schedule;

public interface ISchedulingApi
{
    Task<ApiResult<AgendaDto>> GetAgendaAsync(DateOnly? date, Guid? branchId, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> GetAppointmentAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> ConfirmAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> CheckInAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> StartTreatmentAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> MarkNoShowAsync(Guid id, NoShowRequest request, CancellationToken cancellationToken = default);

    /// <summary>A patient who arrives without an appointment: created now, straight into the waiting room.</summary>
    Task<ApiResult<AppointmentDto>> WalkInAsync(WalkInRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<AppointmentDto>> AssignAsync(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<List<AppointmentHistoryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<BlockedSlotDto>> BlockAsync(CreateBlockedSlotRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<bool>> UnblockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<List<ChairDto>>> GetChairsAsync(CancellationToken cancellationToken = default);

    /// <summary>The clinic's branches (Admin only).</summary>
    Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<ChairDto>> CreateChairAsync(SaveChairRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<ChairDto>> UpdateChairAsync(Guid id, SaveChairRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<List<DentistDto>>> GetDentistsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<DentistDto>> SaveWorkingPeriodsAsync(Guid dentistId, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken = default);
}

public sealed class SchedulingApi(HttpClient http, ISessionService session) : ApiClient(http, session), ISchedulingApi
{
    public Task<ApiResult<AgendaDto>> GetAgendaAsync(DateOnly? date, Guid? branchId, CancellationToken cancellationToken = default)
    {
        var parameters = new List<string>();
        if (date is { } day)
        {
            parameters.Add($"date={day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        }

        if (branchId is { } id)
        {
            parameters.Add($"branchId={id}");
        }

        return GetAsync<AgendaDto>(parameters.Count == 0 ? "api/agenda" : $"api/agenda?{string.Join('&', parameters)}", cancellationToken);
    }

    public Task<ApiResult<AppointmentDto>> GetAppointmentAsync(Guid id, CancellationToken cancellationToken = default)
        => GetAsync<AppointmentDto>($"api/appointments/{id}", cancellationToken);

    public Task<ApiResult<AppointmentDto>> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>("api/appointments", request, cancellationToken);

    public Task<ApiResult<AppointmentDto>> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/reschedule", request, cancellationToken);

    public Task<ApiResult<AppointmentDto>> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/cancel", request, cancellationToken);

    public Task<ApiResult<AppointmentDto>> ConfirmAsync(Guid id, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/confirm", new { }, cancellationToken);

    public Task<ApiResult<AppointmentDto>> CheckInAsync(Guid id, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/check-in", new { }, cancellationToken);

    public Task<ApiResult<AppointmentDto>> StartTreatmentAsync(Guid id, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/start-treatment", new { }, cancellationToken);

    public Task<ApiResult<AppointmentDto>> MarkNoShowAsync(Guid id, NoShowRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/no-show", request, cancellationToken);

    public Task<ApiResult<AppointmentDto>> WalkInAsync(WalkInRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>("api/appointments/walk-in", request, cancellationToken);

    public Task<ApiResult<AppointmentDto>> AssignAsync(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken = default)
        => PostAsync<AppointmentDto>($"api/appointments/{id}/assign", request, cancellationToken);

    public Task<ApiResult<List<AppointmentHistoryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default)
        => GetAsync<List<AppointmentHistoryDto>>($"api/appointments/{id}/history", cancellationToken);

    public Task<ApiResult<BlockedSlotDto>> BlockAsync(CreateBlockedSlotRequest request, CancellationToken cancellationToken = default)
        => PostAsync<BlockedSlotDto>("api/blocked-slots", request, cancellationToken);

    public Task<ApiResult<bool>> UnblockAsync(Guid id, CancellationToken cancellationToken = default)
        => DeleteAsync($"api/blocked-slots/{id}", cancellationToken);

    public Task<ApiResult<List<ChairDto>>> GetChairsAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<ChairDto>>("api/chairs", cancellationToken);

    public Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<BranchDto>>("api/branches", cancellationToken);

    public Task<ApiResult<ChairDto>> CreateChairAsync(SaveChairRequest request, CancellationToken cancellationToken = default)
        => PostAsync<ChairDto>("api/chairs", request, cancellationToken);

    public Task<ApiResult<ChairDto>> UpdateChairAsync(Guid id, SaveChairRequest request, CancellationToken cancellationToken = default)
        => PutAsync<ChairDto>($"api/chairs/{id}", request, cancellationToken);

    public Task<ApiResult<List<DentistDto>>> GetDentistsAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<DentistDto>>("api/dentists", cancellationToken);

    public Task<ApiResult<DentistDto>> SaveWorkingPeriodsAsync(Guid dentistId, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken = default)
        => PutAsync<DentistDto>($"api/dentists/{dentistId}/working-periods", request, cancellationToken);
}
