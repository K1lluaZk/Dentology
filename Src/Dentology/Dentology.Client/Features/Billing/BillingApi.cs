using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Billing;

namespace Dentology.Client.Features.Billing;

public interface IBillingApi
{
    /// <summary>Patients who owe something, largest balance first.</summary>
    Task<ApiResult<List<PendingAccountDto>>> GetPendingAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<PatientAccountDto>> GetAccountAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<ApiResult<PaymentDto>> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>The PDF receipt of a payment.</summary>
    Task<ApiResult<byte[]>> GetReceiptAsync(Guid paymentId, CancellationToken cancellationToken = default);

    /// <summary>The branch's open shift and last closing; the user's branch when none is given.</summary>
    Task<ApiResult<CashRegisterDto>> GetCashRegisterAsync(Guid? branchId = null, CancellationToken cancellationToken = default);

    Task<ApiResult<CashSessionDto>> OpenSessionAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<CashSessionDto>> CloseSessionAsync(Guid sessionId, CloseCashSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary>The shift's payments, oldest first.</summary>
    Task<ApiResult<List<PaymentDto>>> GetSessionPaymentsAsync(Guid sessionId, CancellationToken cancellationToken = default);
}

public sealed class BillingApi(HttpClient http, ISessionService session) : ApiClient(http, session), IBillingApi
{
    public Task<ApiResult<List<PendingAccountDto>>> GetPendingAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<PendingAccountDto>>("api/billing/pending", cancellationToken);

    public Task<ApiResult<PatientAccountDto>> GetAccountAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<PatientAccountDto>($"api/patients/{patientId}/account", cancellationToken);

    public Task<ApiResult<PaymentDto>> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default)
        => PostAsync<PaymentDto>("api/payments", request, cancellationToken);

    public Task<ApiResult<byte[]>> GetReceiptAsync(Guid paymentId, CancellationToken cancellationToken = default)
        => GetBytesAsync($"api/payments/{paymentId}/receipt", cancellationToken);

    public Task<ApiResult<CashRegisterDto>> GetCashRegisterAsync(Guid? branchId = null, CancellationToken cancellationToken = default)
        => GetAsync<CashRegisterDto>(branchId is { } id ? $"api/cash-register?branchId={id}" : "api/cash-register", cancellationToken);

    public Task<ApiResult<CashSessionDto>> OpenSessionAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default)
        => PostAsync<CashSessionDto>("api/cash-sessions", request, cancellationToken);

    public Task<ApiResult<CashSessionDto>> CloseSessionAsync(Guid sessionId, CloseCashSessionRequest request, CancellationToken cancellationToken = default)
        => PostAsync<CashSessionDto>($"api/cash-sessions/{sessionId}/close", request, cancellationToken);

    public Task<ApiResult<List<PaymentDto>>> GetSessionPaymentsAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => GetAsync<List<PaymentDto>>($"api/cash-sessions/{sessionId}/payments", cancellationToken);
}
