using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Treatment;

namespace Dentology.Client.Features.TreatmentPlans;

public interface ITreatmentPlansApi
{
    /// <summary>The patient's plans, newest first.</summary>
    Task<ApiResult<List<TreatmentPlanSummaryDto>>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> GetAsync(Guid planId, CancellationToken cancellationToken = default);

    /// <summary>The patient's approved plans with items still to do (what a visit can carry out).</summary>
    Task<ApiResult<List<TreatmentPlanDto>>> GetActiveAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> CreateAsync(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> SaveAsync(Guid planId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> RejectAsync(Guid planId, RejectTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<TreatmentPlanDto>> CancelAsync(Guid planId, CancelTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<byte[]>> GetQuoteAsync(Guid planId, CancellationToken cancellationToken = default);
}

public sealed class TreatmentPlansApi(HttpClient http, ISessionService session) : ApiClient(http, session), ITreatmentPlansApi
{
    public Task<ApiResult<List<TreatmentPlanSummaryDto>>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<TreatmentPlanSummaryDto>>($"api/patients/{patientId}/treatment-plans", cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> GetAsync(Guid planId, CancellationToken cancellationToken = default)
        => GetAsync<TreatmentPlanDto>($"api/treatment-plans/{planId}", cancellationToken);

    public Task<ApiResult<List<TreatmentPlanDto>>> GetActiveAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<TreatmentPlanDto>>($"api/patients/{patientId}/treatment-plans/active", cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> CreateAsync(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
        => PostAsync<TreatmentPlanDto>($"api/patients/{patientId}/treatment-plans", request, cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> SaveAsync(Guid planId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
        => PutAsync<TreatmentPlanDto>($"api/treatment-plans/{planId}", request, cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
        => PostAsync<TreatmentPlanDto>($"api/treatment-plans/{planId}/approve", request, cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> RejectAsync(Guid planId, RejectTreatmentPlanRequest request, CancellationToken cancellationToken = default)
        => PostAsync<TreatmentPlanDto>($"api/treatment-plans/{planId}/reject", request, cancellationToken);

    public Task<ApiResult<TreatmentPlanDto>> CancelAsync(Guid planId, CancelTreatmentPlanRequest request, CancellationToken cancellationToken = default)
        => PostAsync<TreatmentPlanDto>($"api/treatment-plans/{planId}/cancel", request, cancellationToken);

    public Task<ApiResult<byte[]>> GetQuoteAsync(Guid planId, CancellationToken cancellationToken = default)
        => GetBytesAsync($"api/treatment-plans/{planId}/quote", cancellationToken);
}
