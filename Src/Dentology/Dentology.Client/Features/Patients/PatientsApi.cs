using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Features.Patients;

/// <summary>
/// Criteria of the patient list. <see cref="InsuranceFilter"/>: null = all, "none" = Privado, or an insurer id.
/// <see cref="WithMedicalAlerts"/>: only patients with an active medical alert.
/// </summary>
public sealed record PatientQuery(string? Search, string? InsuranceFilter, int Page, int PageSize = 20, bool WithMedicalAlerts = false);

public interface IPatientsApi
{
    Task<ApiResult<PagedResult<PatientListItemDto>>> SearchAsync(PatientQuery query, CancellationToken cancellationToken = default);

    Task<ApiResult<PatientDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<PatientDto>> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<PatientDto>> UpdateAsync(Guid id, SavePatientRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<List<InsuranceProviderDto>>> GetInsuranceProvidersAsync(CancellationToken cancellationToken = default);
}

public sealed class PatientsApi(HttpClient http, ISessionService session) : ApiClient(http, session), IPatientsApi
{
    public const string WithoutInsurance = "none";

    public Task<ApiResult<PagedResult<PatientListItemDto>>> SearchAsync(PatientQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parameters = new List<string> { $"page={query.Page}", $"pageSize={query.PageSize}" };
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            parameters.Add($"search={Uri.EscapeDataString(query.Search.Trim())}");
        }

        if (query.WithMedicalAlerts)
        {
            parameters.Add("withMedicalAlerts=true");
        }

        if (query.InsuranceFilter == WithoutInsurance)
        {
            parameters.Add("withoutInsurance=true");
        }
        else if (Guid.TryParse(query.InsuranceFilter, out var providerId))
        {
            parameters.Add($"insuranceProviderId={providerId}");
        }

        return GetAsync<PagedResult<PatientListItemDto>>($"api/patients?{string.Join('&', parameters)}", cancellationToken);
    }

    public Task<ApiResult<PatientDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => GetAsync<PatientDto>($"api/patients/{id}", cancellationToken);

    public Task<ApiResult<PatientDto>> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken = default)
        => PostAsync<PatientDto>("api/patients", request, cancellationToken);

    public Task<ApiResult<PatientDto>> UpdateAsync(Guid id, SavePatientRequest request, CancellationToken cancellationToken = default)
        => PutAsync<PatientDto>($"api/patients/{id}", request, cancellationToken);

    public Task<ApiResult<List<InsuranceProviderDto>>> GetInsuranceProvidersAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<InsuranceProviderDto>>("api/insurance-providers", cancellationToken);
}
