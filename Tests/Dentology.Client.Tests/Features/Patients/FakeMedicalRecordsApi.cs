using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Tests.Features.Patients;

/// <summary>In-memory anamnesis and alerts for one or more patients; records what was sent.</summary>
internal sealed class FakeMedicalRecordsApi : IMedicalRecordsApi
{
    public List<MedicalHistoryDto> History { get; } = [];

    public List<MedicalAlertDto> Alerts { get; } = [];

    public ApiError? HistoryError { get; set; }

    public ApiError? AlertsError { get; set; }

    public ApiError? SaveError { get; set; }

    public SaveMedicalHistoryRequest? LastSavedHistory { get; private set; }

    public CreateMedicalAlertRequest? LastAddedAlert { get; private set; }

    public (Guid AlertId, string Reason)? LastDeactivation { get; private set; }

    public int AlertLoads { get; private set; }

    public Task<ApiResult<List<MedicalHistoryDto>>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Task.FromResult(HistoryError is null ? ApiResult.Ok(History.OrderByDescending(h => h.Version).ToList()) : ApiResult.Fail<List<MedicalHistoryDto>>(HistoryError));

    public Task<ApiResult<MedicalHistoryDto>> SaveHistoryAsync(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken = default)
    {
        LastSavedHistory = request;
        if (SaveError is not null)
        {
            return Task.FromResult(ApiResult.Fail<MedicalHistoryDto>(SaveError));
        }

        var saved = new MedicalHistoryDto(Guid.NewGuid(), request.BaseVersion + 1, request.Diseases, request.Medications, request.Allergies,
            request.Surgeries, request.IsPregnant, request.Habits, request.Notes, DateTime.UtcNow, "Dr. Carlos Méndez");
        History.Add(saved);
        return Task.FromResult(ApiResult.Ok(saved));
    }

    public Task<ApiResult<List<MedicalAlertDto>>> GetAlertsAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        AlertLoads++;
        return Task.FromResult(AlertsError is null ? ApiResult.Ok(Alerts.ToList()) : ApiResult.Fail<List<MedicalAlertDto>>(AlertsError));
    }

    public Task<ApiResult<MedicalAlertDto>> AddAlertAsync(Guid patientId, CreateMedicalAlertRequest request, CancellationToken cancellationToken = default)
    {
        LastAddedAlert = request;
        if (SaveError is not null)
        {
            return Task.FromResult(ApiResult.Fail<MedicalAlertDto>(SaveError));
        }

        var alert = Alert(request.Description, request.Severity);
        Alerts.Add(alert);
        return Task.FromResult(ApiResult.Ok(alert));
    }

    public Task<ApiResult<MedicalAlertDto>> DeactivateAlertAsync(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken = default)
    {
        LastDeactivation = (alertId, request.Reason);
        if (SaveError is not null)
        {
            return Task.FromResult(ApiResult.Fail<MedicalAlertDto>(SaveError));
        }

        var index = Alerts.FindIndex(a => a.Id == alertId);
        Alerts[index] = Alerts[index] with
        {
            IsActive = false,
            DeactivatedAt = DateTime.UtcNow,
            DeactivatedBy = "Dr. Carlos Méndez",
            DeactivationReason = request.Reason,
        };
        return Task.FromResult(ApiResult.Ok(Alerts[index]));
    }

    public static MedicalAlertDto Alert(string description, string severity, bool active = true) => new(
        Guid.NewGuid(), description, severity, active, new DateTime(2026, 11, 12, 14, 0, 0, DateTimeKind.Utc), "Laura Peña",
        active ? null : new DateTime(2026, 10, 1, 14, 0, 0, DateTimeKind.Utc), active ? null : "Dr. Carlos Méndez", active ? null : "Ya no aplica");

    public static MedicalHistoryDto Version(int version, string? medications, string? author = "Dr. Carlos Méndez") => new(
        Guid.NewGuid(), version, "Ninguna conocida", medications, "Penicilina (urticaria)", null, false, "Bruxismo nocturno", null,
        new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc), author);
}
