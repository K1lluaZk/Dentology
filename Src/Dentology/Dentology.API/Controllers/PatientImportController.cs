using Dentology.Application.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Infrastructure.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// Patient import from the clinic's old spreadsheet (CSV, .xlsx or .xls, one patient per row). Admin only:
/// it is part of setting up the clinic. Check the file first (<c>preview</c>), then import it.
/// </summary>
[ApiController]
[Route("api/patients/import")]
[Authorize(Policy = Permissions.Settings)]
[RequestSizeLimit(PatientImportLimits.MaxFileBytes + RequestOverhead)]
[RequestFormLimits(MultipartBodyLengthLimit = PatientImportLimits.MaxFileBytes + RequestOverhead)]
public sealed class PatientImportController(IPatientImportService import) : ControllerBase
{
    /// <summary>Room for the multipart headers around the file.</summary>
    private const long RequestOverhead = 64 * 1024;

    /// <summary>What would happen to each row. Changes nothing.</summary>
    [HttpPost("preview")]
    public async Task<PatientImportPreviewDto> Preview(IFormFile file, CancellationToken cancellationToken)
    {
        await using var content = Open(file);
        return await import.PreviewAsync(content, file.FileName, cancellationToken);
    }

    /// <summary>Creates the ready rows' patients; errors and existing patients are skipped.</summary>
    [HttpPost]
    public async Task<PatientImportResultDto> Import(IFormFile file, CancellationToken cancellationToken)
    {
        await using var content = Open(file);
        return await import.ImportAsync(content, file.FileName, cancellationToken);
    }

    private static Stream Open(IFormFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Length > PatientImportLimits.MaxFileBytes
            ? throw new BusinessRuleException(PatientImportErrorCodes.FileTooLarge, "The file is larger than 5 MB.")
            : file.OpenReadStream();
    }
}
