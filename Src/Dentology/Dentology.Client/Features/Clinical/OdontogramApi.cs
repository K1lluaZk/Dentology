using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Features.Clinical;

public interface IOdontogramApi
{
    /// <summary>The newest chart, or a given version (0 = empty chart).</summary>
    Task<ApiResult<OdontogramDto>> GetAsync(Guid patientId, int? version = null, CancellationToken cancellationToken = default);

    /// <summary>Every saved version, newest first.</summary>
    Task<ApiResult<List<OdontogramVersionDto>>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<OdontogramDto>> SaveAsync(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<byte[]>> GetPdfAsync(Guid patientId, int version, CancellationToken cancellationToken = default);
}

public sealed class OdontogramApi(HttpClient http, ISessionService session) : ApiClient(http, session), IOdontogramApi
{
    public Task<ApiResult<OdontogramDto>> GetAsync(Guid patientId, int? version = null, CancellationToken cancellationToken = default)
        => GetAsync<OdontogramDto>(
            version is { } number ? $"api/patients/{patientId}/odontogram?version={number}" : $"api/patients/{patientId}/odontogram",
            cancellationToken);

    public Task<ApiResult<List<OdontogramVersionDto>>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<OdontogramVersionDto>>($"api/patients/{patientId}/odontogram/versions", cancellationToken);

    public Task<ApiResult<OdontogramDto>> SaveAsync(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken = default)
        => PutAsync<OdontogramDto>($"api/patients/{patientId}/odontogram", request, cancellationToken);

    public Task<ApiResult<byte[]>> GetPdfAsync(Guid patientId, int version, CancellationToken cancellationToken = default)
        => GetBytesAsync($"api/patients/{patientId}/odontogram/pdf?version={version}", cancellationToken);
}
