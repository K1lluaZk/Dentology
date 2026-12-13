using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Features.Patients;

public interface IPatientImportApi
{
    /// <summary>What would happen to each row of the file; changes nothing.</summary>
    Task<ApiResult<PatientImportPreviewDto>> PreviewAsync(byte[] content, string fileName, CancellationToken cancellationToken = default);

    /// <summary>Creates the patients of the file's ready rows.</summary>
    Task<ApiResult<PatientImportResultDto>> ImportAsync(byte[] content, string fileName, CancellationToken cancellationToken = default);
}

public sealed class PatientImportApi(HttpClient http, ISessionService session) : ApiClient(http, session), IPatientImportApi
{
    public Task<ApiResult<PatientImportPreviewDto>> PreviewAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
        => PostFileAsync<PatientImportPreviewDto>("api/patients/import/preview", content, fileName, cancellationToken);

    public Task<ApiResult<PatientImportResultDto>> ImportAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
        => PostFileAsync<PatientImportResultDto>("api/patients/import", content, fileName, cancellationToken);
}
