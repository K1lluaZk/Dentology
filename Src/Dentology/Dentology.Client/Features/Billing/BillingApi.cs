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

    /// <summary>The shift's payments, voided ones included, oldest first.</summary>
    Task<ApiResult<List<PaymentDto>>> GetSessionPaymentsAsync(Guid sessionId, CancellationToken cancellationToken = default);

    Task<ApiResult<CashSessionDto>> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Invoices issued in the shift, oldest first.</summary>
    Task<ApiResult<List<InvoiceDto>>> GetSessionInvoicesAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>The shift report (PDF).</summary>
    Task<ApiResult<byte[]>> GetSessionReportAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Voids a payment while its shift is open (Admin).</summary>
    Task<ApiResult<PaymentDto>> VoidPaymentAsync(Guid paymentId, VoidRequest request, CancellationToken cancellationToken = default);

    /// <summary>The receipt types and whether each can be issued today.</summary>
    Task<ApiResult<List<ReceiptTypeOptionDto>>> GetReceiptTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>Issues an invoice for charges without a payment (e.g. charges paid before without one).</summary>
    Task<ApiResult<InvoiceDto>> IssueInvoiceAsync(IssueInvoiceRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<byte[]>> GetInvoicePdfAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Voids an invoice (Admin); its NCF stays used.</summary>
    Task<ApiResult<InvoiceDto>> VoidInvoiceAsync(Guid invoiceId, VoidRequest request, CancellationToken cancellationToken = default);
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

    public Task<ApiResult<CashSessionDto>> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => GetAsync<CashSessionDto>($"api/cash-sessions/{sessionId}", cancellationToken);

    public Task<ApiResult<List<InvoiceDto>>> GetSessionInvoicesAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => GetAsync<List<InvoiceDto>>($"api/cash-sessions/{sessionId}/invoices", cancellationToken);

    public Task<ApiResult<byte[]>> GetSessionReportAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => GetBytesAsync($"api/cash-sessions/{sessionId}/report", cancellationToken);

    public Task<ApiResult<PaymentDto>> VoidPaymentAsync(Guid paymentId, VoidRequest request, CancellationToken cancellationToken = default)
        => PostAsync<PaymentDto>($"api/payments/{paymentId}/void", request, cancellationToken);

    public Task<ApiResult<List<ReceiptTypeOptionDto>>> GetReceiptTypesAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<ReceiptTypeOptionDto>>("api/invoices/receipt-types", cancellationToken);

    public Task<ApiResult<InvoiceDto>> IssueInvoiceAsync(IssueInvoiceRequest request, CancellationToken cancellationToken = default)
        => PostAsync<InvoiceDto>("api/invoices", request, cancellationToken);

    public Task<ApiResult<byte[]>> GetInvoicePdfAsync(Guid invoiceId, CancellationToken cancellationToken = default)
        => GetBytesAsync($"api/invoices/{invoiceId}/pdf", cancellationToken);

    public Task<ApiResult<InvoiceDto>> VoidInvoiceAsync(Guid invoiceId, VoidRequest request, CancellationToken cancellationToken = default)
        => PostAsync<InvoiceDto>($"api/invoices/{invoiceId}/void", request, cancellationToken);
}
