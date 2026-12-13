using Dentology.Application.Billing;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>NCF ranges (Admin, <c>settings</c>) and fiscal invoices.</summary>
[ApiController]
public sealed class FiscalController(IFiscalService fiscal) : ControllerBase
{
    [HttpGet("api/fiscal-sequences")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<IReadOnlyList<FiscalSequenceDto>> Sequences(CancellationToken cancellationToken)
        => fiscal.GetSequencesAsync(cancellationToken);

    /// <summary>Adds a DGII-authorized range. 400 <c>invalid_fiscal_range</c> or <c>fiscal_range_overlap</c>.</summary>
    [HttpPost("api/fiscal-sequences")]
    [Authorize(Policy = Permissions.Settings)]
    public async Task<ActionResult<FiscalSequenceDto>> AddSequence(AddFiscalSequenceRequest request, CancellationToken cancellationToken)
    {
        var sequence = await fiscal.AddSequenceAsync(request, cancellationToken).ConfigureAwait(false);
        return StatusCode(StatusCodes.Status201Created, sequence);
    }

    [HttpPost("api/fiscal-sequences/{id:guid}/retire")]
    [Authorize(Policy = Permissions.Settings)]
    public Task<FiscalSequenceDto> Retire(Guid id, CancellationToken cancellationToken)
        => fiscal.RetireSequenceAsync(id, cancellationToken);

    /// <summary>The receipt types and whether each can be issued today.</summary>
    [HttpGet("api/invoices/receipt-types")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<IReadOnlyList<ReceiptTypeOptionDto>> ReceiptTypes(CancellationToken cancellationToken)
        => fiscal.GetReceiptTypesAsync(cancellationToken);

    /// <summary>
    /// Issues an invoice for charges of one patient. 409 <c>no_fiscal_sequence</c> or <c>clinic_tax_id_required</c>;
    /// 400 <c>charges_already_invoiced</c>, <c>customer_tax_id_required</c> or <c>invalid_customer_tax_id</c>.
    /// </summary>
    [HttpPost("api/invoices")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public async Task<ActionResult<InvoiceDto>> Issue(IssueInvoiceRequest request, CancellationToken cancellationToken)
    {
        var invoice = await fiscal.IssueAsync(request, cancellationToken).ConfigureAwait(false);
        return CreatedAtAction(nameof(Get), new { id = invoice.Id }, invoice);
    }

    [HttpGet("api/invoices/{id:guid}")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public Task<InvoiceDto> Get(Guid id, CancellationToken cancellationToken)
        => fiscal.GetInvoiceAsync(id, cancellationToken);

    /// <summary>The invoice (PDF).</summary>
    [HttpGet("api/invoices/{id:guid}/pdf")]
    [Authorize(Policy = Permissions.PaymentsRecord)]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken cancellationToken)
    {
        var (pdf, fileName) = await fiscal.GetInvoicePdfAsync(id, cancellationToken).ConfigureAwait(false);
        return File(pdf, "application/pdf", fileName);
    }

    /// <summary>Voids the invoice (Admin, <c>payments.void</c>). 400 <c>void_reason_required</c>; 409 <c>already_voided</c>.</summary>
    [HttpPost("api/invoices/{id:guid}/void")]
    [Authorize(Policy = Permissions.PaymentsVoid)]
    public Task<InvoiceDto> Void(Guid id, VoidRequest request, CancellationToken cancellationToken)
        => fiscal.VoidInvoiceAsync(id, request, cancellationToken);
}
