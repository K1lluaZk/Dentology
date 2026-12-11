using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Features.Patients;

public interface IMedicalRecordsApi
{
    /// <summary>Every anamnesis version, newest first.</summary>
    Task<ApiResult<List<MedicalHistoryDto>>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<MedicalHistoryDto>> SaveHistoryAsync(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Active and deactivated alerts, active ones first.</summary>
    Task<ApiResult<List<MedicalAlertDto>>> GetAlertsAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<MedicalAlertDto>> AddAlertAsync(Guid patientId, CreateMedicalAlertRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<MedicalAlertDto>> DeactivateAlertAsync(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class MedicalRecordsApi(HttpClient http, ISessionService session) : ApiClient(http, session), IMedicalRecordsApi
{
    public Task<ApiResult<List<MedicalHistoryDto>>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<MedicalHistoryDto>>($"api/patients/{patientId}/medical-history", cancellationToken);

    public Task<ApiResult<MedicalHistoryDto>> SaveHistoryAsync(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken = default)
        => PutAsync<MedicalHistoryDto>($"api/patients/{patientId}/medical-history", request, cancellationToken);

    public Task<ApiResult<List<MedicalAlertDto>>> GetAlertsAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<MedicalAlertDto>>($"api/patients/{patientId}/medical-alerts?includeInactive=true", cancellationToken);

    public Task<ApiResult<MedicalAlertDto>> AddAlertAsync(Guid patientId, CreateMedicalAlertRequest request, CancellationToken cancellationToken = default)
        => PostAsync<MedicalAlertDto>($"api/patients/{patientId}/medical-alerts", request, cancellationToken);

    public Task<ApiResult<MedicalAlertDto>> DeactivateAlertAsync(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken = default)
        => PostAsync<MedicalAlertDto>($"api/patients/{patientId}/medical-alerts/{alertId}/deactivate", request, cancellationToken);
}
