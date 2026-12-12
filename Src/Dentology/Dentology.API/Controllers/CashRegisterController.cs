using Dentology.Application.Billing;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Cash register shifts per branch: open with a float, record payments, close with the cash count.</summary>
[ApiController]
public sealed class CashRegisterController(ICashRegisterService cashRegister) : ControllerBase
{
    /// <summary>The branch's open shift (if any) and its last closed one.</summary>
    [HttpGet("api/cash-register")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<CashRegisterDto> Get([FromQuery] Guid? branchId, CancellationToken cancellationToken)
        => cashRegister.GetAsync(branchId, cancellationToken);

    /// <summary>Opens a shift. 409 <c>cash_session_already_open</c> when the branch has one.</summary>
    [HttpPost("api/cash-sessions")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public async Task<ActionResult<CashSessionDto>> Open(OpenCashSessionRequest request, CancellationToken cancellationToken)
    {
        var session = await cashRegister.OpenAsync(request, cancellationToken).ConfigureAwait(false);
        return StatusCode(StatusCodes.Status201Created, session);
    }

    /// <summary>Closes the shift. A difference between counted and expected cash needs notes.</summary>
    [HttpPost("api/cash-sessions/{id:guid}/close")]
    [Authorize(Policy = Permissions.CashClosing)]
    public Task<CashSessionDto> Close(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken)
        => cashRegister.CloseAsync(id, request, cancellationToken);

    [HttpGet("api/cash-sessions/{id:guid}/payments")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<IReadOnlyList<PaymentDto>> Payments(Guid id, CancellationToken cancellationToken)
        => cashRegister.GetPaymentsAsync(id, cancellationToken);
}
