using Dentology.Application.Billing;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Patient accounts and payments (Admin and Receptionist, <c>payments.record</c>).</summary>
[ApiController]
[Authorize(Policy = Permissions.PaymentsRecord)]
public sealed class BillingController(IBillingService billing) : ControllerBase
{
    /// <summary>Patients who owe something, biggest balance first.</summary>
    [HttpGet("api/billing/pending")]
    public Task<IReadOnlyList<PendingAccountDto>> Pending(CancellationToken cancellationToken)
        => billing.GetPendingAccountsAsync(cancellationToken);

    /// <summary>The patient's charges, payments and balance.</summary>
    [HttpGet("api/patients/{patientId:guid}/account")]
    public Task<PatientAccountDto> Account(Guid patientId, CancellationToken cancellationToken)
        => billing.GetAccountAsync(patientId, cancellationToken);

    /// <summary>
    /// Records a full or partial payment into the branch's open cash session (409 <c>no_open_cash_session</c>
    /// otherwise). The appointments it pays move to Completed.
    /// </summary>
    [HttpPost("api/payments")]
    public async Task<ActionResult<PaymentDto>> Record(RecordPaymentRequest request, CancellationToken cancellationToken)
    {
        var payment = await billing.RecordPaymentAsync(request, cancellationToken).ConfigureAwait(false);
        return CreatedAtAction(nameof(Get), new { id = payment.Id }, payment);
    }

    [HttpGet("api/payments/{id:guid}")]
    public Task<PaymentDto> Get(Guid id, CancellationToken cancellationToken)
        => billing.GetPaymentAsync(id, cancellationToken);

    /// <summary>The payment's receipt (PDF).</summary>
    [HttpGet("api/payments/{id:guid}/receipt")]
    public async Task<IActionResult> Receipt(Guid id, CancellationToken cancellationToken)
    {
        var (pdf, fileName) = await billing.GetReceiptAsync(id, cancellationToken).ConfigureAwait(false);
        return File(pdf, "application/pdf", fileName);
    }
}
