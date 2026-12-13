using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinics;

namespace Dentology.Client.Features.Billing;

/// <summary>The clinic's RNC and its NCF ranges (Admin).</summary>
public interface IFiscalSettingsApi
{
    Task<ApiResult<ClinicDto>> GetClinicAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<ClinicDto>> UpdateClinicAsync(UpdateClinicRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<List<FiscalSequenceDto>>> GetSequencesAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<FiscalSequenceDto>> AddSequenceAsync(AddFiscalSequenceRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<FiscalSequenceDto>> RetireSequenceAsync(Guid sequenceId, CancellationToken cancellationToken = default);
}

public sealed class FiscalSettingsApi(HttpClient http, ISessionService session) : ApiClient(http, session), IFiscalSettingsApi
{
    public Task<ApiResult<ClinicDto>> GetClinicAsync(CancellationToken cancellationToken = default)
        => GetAsync<ClinicDto>("api/clinic", cancellationToken);

    public Task<ApiResult<ClinicDto>> UpdateClinicAsync(UpdateClinicRequest request, CancellationToken cancellationToken = default)
        => PutAsync<ClinicDto>("api/clinic", request, cancellationToken);

    public Task<ApiResult<List<FiscalSequenceDto>>> GetSequencesAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<FiscalSequenceDto>>("api/fiscal-sequences", cancellationToken);

    public Task<ApiResult<FiscalSequenceDto>> AddSequenceAsync(AddFiscalSequenceRequest request, CancellationToken cancellationToken = default)
        => PostAsync<FiscalSequenceDto>("api/fiscal-sequences", request, cancellationToken);

    public Task<ApiResult<FiscalSequenceDto>> RetireSequenceAsync(Guid sequenceId, CancellationToken cancellationToken = default)
        => PostAsync<FiscalSequenceDto>($"api/fiscal-sequences/{sequenceId}/retire", new { }, cancellationToken);
}
