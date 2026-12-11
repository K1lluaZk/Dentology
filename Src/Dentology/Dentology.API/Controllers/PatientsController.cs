using Dentology.Application.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Patients of the signed-in user's clinic. Everyone reads; Admin, Dentist and Receptionist write.</summary>
[ApiController]
[Route("api/patients")]
public sealed class PatientsController(IPatientService patientService) : ControllerBase
{
    /// <summary>
    /// Search by name (any word order, accents ignored), cédula or phone (3+ digits).
    /// Filter by insurer, or <c>withoutInsurance=true</c> for "Privado";
    /// <c>withMedicalAlerts=true</c> keeps patients with an active medical alert.
    /// </summary>
    [HttpGet]
    public Task<PagedResult<PatientListItemDto>> Search(
        [FromQuery] string? search,
        [FromQuery] Guid? insuranceProviderId,
        [FromQuery] bool withoutInsurance,
        [FromQuery] bool withMedicalAlerts,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PatientService.DefaultPageSize,
        CancellationToken cancellationToken = default)
        => patientService.SearchAsync(search, insuranceProviderId, withoutInsurance, page, pageSize, withMedicalAlerts, cancellationToken);

    [HttpGet("{id:guid}")]
    public Task<PatientDto> Get(Guid id, CancellationToken cancellationToken)
        => patientService.GetAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = Permissions.PatientsManage)]
    public async Task<ActionResult<PatientDto>> Create(SavePatientRequest request, CancellationToken cancellationToken)
    {
        var patient = await patientService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = patient.Id }, patient);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.PatientsManage)]
    public Task<PatientDto> Update(Guid id, SavePatientRequest request, CancellationToken cancellationToken)
        => patientService.UpdateAsync(id, request, cancellationToken);
}
