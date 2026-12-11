using System.Net;
using System.Text.Json;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Tests.Features.Patients;

/// <summary>In-memory patient API: filters <see cref="Patients"/> by text and records every call.</summary>
internal sealed class FakePatientsApi : IPatientsApi
{
    public List<PatientListItemDto> Patients { get; } = [];

    public List<InsuranceProviderDto> Providers { get; } = [];

    public Dictionary<Guid, PatientDto> Records { get; } = [];

    public List<PatientQuery> Queries { get; } = [];

    public ApiError? SearchError { get; set; }

    public ApiError? GetError { get; set; }

    public ApiError? SaveError { get; set; }

    public SavePatientRequest? LastSaved { get; private set; }

    public Guid? LastUpdatedId { get; private set; }

    public Task<ApiResult<PagedResult<PatientListItemDto>>> SearchAsync(PatientQuery query, CancellationToken cancellationToken = default)
    {
        Queries.Add(query);
        if (SearchError is not null)
        {
            return Task.FromResult(ApiResult.Fail<PagedResult<PatientListItemDto>>(SearchError));
        }

        var matches = Patients
            .Where(p => string.IsNullOrWhiteSpace(query.Search) || p.FullName.Contains(query.Search, StringComparison.OrdinalIgnoreCase))
            .Where(p => query.InsuranceFilter != PatientsApi.WithoutInsurance || p.InsuranceName is null)
            .Where(p => !query.WithMedicalAlerts || p.ActiveAlertCount > 0)
            .ToList();
        var page = matches.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return Task.FromResult(ApiResult.Ok(new PagedResult<PatientListItemDto>(page, matches.Count, query.Page, query.PageSize)));
    }

    public Task<ApiResult<PatientDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (GetError is not null)
        {
            return Task.FromResult(ApiResult.Fail<PatientDto>(GetError));
        }

        return Task.FromResult(Records.TryGetValue(id, out var patient)
            ? ApiResult.Ok(patient)
            : ApiResult.Fail<PatientDto>(Error(HttpStatusCode.NotFound, "not_found")));
    }

    public Task<ApiResult<PatientDto>> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken = default)
    {
        LastSaved = request;
        return Task.FromResult(SaveError is null ? ApiResult.Ok(Saved(Guid.NewGuid(), request)) : ApiResult.Fail<PatientDto>(SaveError));
    }

    public Task<ApiResult<PatientDto>> UpdateAsync(Guid id, SavePatientRequest request, CancellationToken cancellationToken = default)
    {
        LastSaved = request;
        LastUpdatedId = id;
        return Task.FromResult(SaveError is null ? ApiResult.Ok(Saved(id, request)) : ApiResult.Fail<PatientDto>(SaveError));
    }

    public Task<ApiResult<List<InsuranceProviderDto>>> GetInsuranceProvidersAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Providers.ToList()));

    public static ApiError Error(HttpStatusCode status, string code, params (string Key, string Value)[] extensions)
    {
        var values = extensions.ToDictionary(e => e.Key, e => JsonSerializer.SerializeToElement(e.Value));
        values["code"] = JsonSerializer.SerializeToElement(code);
        return new ApiError(status, code, values);
    }

    public static PatientListItemDto Row(string name, string? insurance = null, int number = 1)
        => new(Guid.NewGuid(), $"HC-{number:0000}", name, "001-0000000-1", "809-555-0100", insurance, 40);

    private static PatientDto Saved(Guid id, SavePatientRequest request)
        => new(id, "HC-0009", request.FirstName, request.LastName, $"{request.FirstName} {request.LastName}", request.NationalId,
            request.BirthDate, null, request.Sex, request.Phone, request.Email, request.Address, null, null, DateTime.UtcNow);
}
