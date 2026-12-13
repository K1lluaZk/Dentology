using Dentology.Application.Clinical;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>The patient's odontogram: Admin, Dentist and Assistant read it; only dentists chart it.</summary>
[ApiController]
[Route("api/patients/{patientId:guid}/odontogram")]
public sealed class OdontogramController(IOdontogramService odontograms) : ControllerBase
{
    /// <summary>The newest version, or <c>version</c> (0 = empty chart). 404 for an unknown version.</summary>
    [HttpGet]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public Task<OdontogramDto> Get(Guid patientId, [FromQuery] int? version, CancellationToken cancellationToken)
        => odontograms.GetAsync(patientId, version, cancellationToken);

    /// <summary>Every saved version, newest first (to view the chart as of any date).</summary>
    [HttpGet("versions")]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public Task<IReadOnlyList<OdontogramVersionDto>> Versions(Guid patientId, CancellationToken cancellationToken)
        => odontograms.GetVersionsAsync(patientId, cancellationToken);

    /// <summary>Saves the whole chart as the next version. 409 <c>odontogram_outdated</c> on a stale screen.</summary>
    [HttpPut]
    [Authorize(Policy = Permissions.ClinicalRecordsEdit)]
    public Task<OdontogramDto> Save(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken)
        => odontograms.SaveAsync(patientId, request, cancellationToken);

    [HttpGet("pdf")]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public async Task<IActionResult> Pdf(Guid patientId, [FromQuery] int? version, CancellationToken cancellationToken)
    {
        var (pdf, fileName) = await odontograms.PdfAsync(patientId, version, cancellationToken);
        return File(pdf, "application/pdf", fileName);
    }
}
