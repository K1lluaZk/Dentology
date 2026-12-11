using Dentology.Application.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// A patient's anamnesis and medical alerts. Alerts: everyone reads and adds, only a dentist deactivates.
/// Anamnesis: clinical roles read (Admin, Dentist, Assistant), only a dentist edits.
/// </summary>
[ApiController]
[Route("api/patients/{patientId:guid}")]
public sealed class MedicalRecordsController(IMedicalRecordService medicalRecords) : ControllerBase
{
    /// <summary>Every anamnesis version, newest first. Empty list = none recorded yet.</summary>
    [HttpGet("medical-history")]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public Task<IReadOnlyList<MedicalHistoryDto>> GetHistory(Guid patientId, CancellationToken cancellationToken)
        => medicalRecords.GetHistoryAsync(patientId, cancellationToken);

    /// <summary>Saves a new version. 409 <c>medical_history_outdated</c> if someone saved after <c>baseVersion</c>.</summary>
    [HttpPut("medical-history")]
    [Authorize(Policy = Permissions.ClinicalRecordsEdit)]
    public Task<MedicalHistoryDto> SaveHistory(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken)
        => medicalRecords.SaveHistoryAsync(patientId, request, cancellationToken);

    /// <summary>Active alerts (severe first); <c>includeInactive=true</c> adds the deactivated ones.</summary>
    [HttpGet("medical-alerts")]
    public Task<IReadOnlyList<MedicalAlertDto>> GetAlerts(
        Guid patientId,
        [FromQuery] bool includeInactive,
        CancellationToken cancellationToken)
        => medicalRecords.GetAlertsAsync(patientId, includeInactive, cancellationToken);

    [HttpPost("medical-alerts")]
    [Authorize(Policy = Permissions.MedicalAlertsAdd)]
    public async Task<ActionResult<MedicalAlertDto>> AddAlert(
        Guid patientId,
        CreateMedicalAlertRequest request,
        CancellationToken cancellationToken)
    {
        var alert = await medicalRecords.AddAlertAsync(patientId, request, cancellationToken);
        return CreatedAtAction(nameof(GetAlerts), new { patientId }, alert);
    }

    [HttpPost("medical-alerts/{alertId:guid}/deactivate")]
    [Authorize(Policy = Permissions.MedicalAlertsDeactivate)]
    public Task<MedicalAlertDto> DeactivateAlert(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken)
        => medicalRecords.DeactivateAlertAsync(patientId, alertId, request, cancellationToken);
}
