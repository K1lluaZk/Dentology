using Dentology.Application.Billing;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Cash register shifts, one per cashier: open with a float, record payments, close with the cash count.</summary>
[ApiController]
public sealed class CashRegisterController(ICashRegisterService cashRegister) : ControllerBase
{
    /// <summary>The user's open shift at the branch (if any), their last closed one and the other open shifts.</summary>
    [HttpGet("api/cash-register")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<CashRegisterDto> Get([FromQuery] Guid? branchId, CancellationToken cancellationToken)
        => cashRegister.GetAsync(branchId, cancellationToken);

    /// <summary>The branch's shifts opened on a local day.</summary>
    [HttpGet("api/cash-sessions")]
    [Authorize(Policy = Permissions.CashClosing)]
    public Task<IReadOnlyList<CashSessionDto>> Day([FromQuery] Guid branchId, [FromQuery] DateOnly date, CancellationToken cancellationToken)
        => cashRegister.GetDayAsync(branchId, date, cancellationToken);

    [HttpGet("api/cash-sessions/{id:guid}")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<CashSessionDto> Get(Guid id, CancellationToken cancellationToken)
        => cashRegister.GetSessionAsync(id, cancellationToken);

    /// <summary>Opens the user's shift. 409 <c>cash_session_already_open</c> when they have one at the branch.</summary>
    [HttpPost("api/cash-sessions")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public async Task<ActionResult<CashSessionDto>> Open(OpenCashSessionRequest request, CancellationToken cancellationToken)
    {
        var session = await cashRegister.OpenAsync(request, cancellationToken).ConfigureAwait(false);
        return StatusCode(StatusCodes.Status201Created, session);
    }

    /// <summary>
    /// Closes the shift (its cashier or an admin; 403 <c>not_your_cash_session</c>). A difference between counted
    /// and expected cash needs notes.
    /// </summary>
    [HttpPost("api/cash-sessions/{id:guid}/close")]
    [Authorize(Policy = Permissions.CashClosing)]
    public Task<CashSessionDto> Close(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken)
        => cashRegister.CloseAsync(id, request, cancellationToken);

    [HttpGet("api/cash-sessions/{id:guid}/payments")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<IReadOnlyList<PaymentDto>> Payments(Guid id, CancellationToken cancellationToken)
        => cashRegister.GetPaymentsAsync(id, cancellationToken);

    [HttpGet("api/cash-sessions/{id:guid}/invoices")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<IReadOnlyList<InvoiceDto>> Invoices(Guid id, CancellationToken cancellationToken)
        => cashRegister.GetInvoicesAsync(id, cancellationToken);

    /// <summary>The shift report (PDF).</summary>
    [HttpGet("api/cash-sessions/{id:guid}/report")]
    [Authorize(Policy = Permissions.CashClosing)]
    public async Task<IActionResult> Report(Guid id, CancellationToken cancellationToken)
    {
        var (pdf, fileName) = await cashRegister.GetReportAsync(id, cancellationToken).ConfigureAwait(false);
        return File(pdf, "application/pdf", fileName);
    }
}
