using Dentology.Application.Treatment;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Treatment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// Treatment plans and their quotes. Every role reads them; dentists write and cancel them; whoever presents the
/// quote (Admin, Dentist, Receptionist) records the patient's approval or rejection.
/// </summary>
[ApiController]
public sealed class TreatmentPlansController(ITreatmentPlanService plans) : ControllerBase
{
    /// <summary>The patient's plans, newest first.</summary>
    [HttpGet("api/patients/{patientId:guid}/treatment-plans")]
    [Authorize(Policy = Permissions.TreatmentPlansView)]
    public Task<IReadOnlyList<TreatmentPlanSummaryDto>> List(Guid patientId, CancellationToken cancellationToken)
        => plans.GetByPatientAsync(patientId, cancellationToken);

    /// <summary>
    /// The patient's approved plans with items still to do, oldest first: what the clinical note offers to mark as
    /// done in the visit.
    /// </summary>
    [HttpGet("api/patients/{patientId:guid}/treatment-plans/active")]
    [Authorize(Policy = Permissions.TreatmentPlansView)]
    public Task<IReadOnlyList<TreatmentPlanDto>> Active(Guid patientId, CancellationToken cancellationToken)
        => plans.GetActiveByPatientAsync(patientId, cancellationToken);

    [HttpPost("api/patients/{patientId:guid}/treatment-plans")]
    [Authorize(Policy = Permissions.TreatmentPlansCreate)]
    public async Task<ActionResult<TreatmentPlanDto>> Create(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken)
    {
        var plan = await plans.CreateAsync(patientId, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = plan.Id }, plan);
    }

    [HttpGet("api/treatment-plans/{id:guid}")]
    [Authorize(Policy = Permissions.TreatmentPlansView)]
    public Task<TreatmentPlanDto> Get(Guid id, CancellationToken cancellationToken)
        => plans.GetAsync(id, cancellationToken);

    /// <summary>Saves the draft. 409 <c>treatment_plan_outdated</c> on a stale screen, <c>treatment_plan_not_draft</c> once decided.</summary>
    [HttpPut("api/treatment-plans/{id:guid}")]
    [Authorize(Policy = Permissions.TreatmentPlansCreate)]
    public Task<TreatmentPlanDto> Save(Guid id, SaveTreatmentPlanRequest request, CancellationToken cancellationToken)
        => plans.SaveAsync(id, request, cancellationToken);

    [HttpPost("api/treatment-plans/{id:guid}/approve")]
    [Authorize(Policy = Permissions.QuotesPresent)]
    public Task<TreatmentPlanDto> Approve(Guid id, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken)
        => plans.ApproveAsync(id, request, cancellationToken);

    [HttpPost("api/treatment-plans/{id:guid}/reject")]
    [Authorize(Policy = Permissions.QuotesPresent)]
    public Task<TreatmentPlanDto> Reject(Guid id, RejectTreatmentPlanRequest request, CancellationToken cancellationToken)
        => plans.RejectAsync(id, request, cancellationToken);

    [HttpPost("api/treatment-plans/{id:guid}/cancel")]
    [Authorize(Policy = Permissions.TreatmentPlansCreate)]
    public Task<TreatmentPlanDto> Cancel(Guid id, CancelTreatmentPlanRequest request, CancellationToken cancellationToken)
        => plans.CancelAsync(id, request, cancellationToken);

    [HttpGet("api/treatment-plans/{id:guid}/quote")]
    [Authorize(Policy = Permissions.TreatmentPlansView)]
    public async Task<IActionResult> Quote(Guid id, CancellationToken cancellationToken)
    {
        var (pdf, fileName) = await plans.QuoteAsync(id, cancellationToken);
        return File(pdf, "application/pdf", fileName);
    }
}
