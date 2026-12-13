using System.ComponentModel.DataAnnotations;
using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Import;

namespace Dentology.Application.Patients;

public interface IPatientImportService
{
    /// <summary>Reads the file and says what would happen to each row, changing nothing.</summary>
    Task<PatientImportPreviewDto> PreviewAsync(Stream content, string fileName, CancellationToken cancellationToken = default);

    /// <summary>Creates the patients of the ready rows in one commit; rows with errors and duplicates are skipped.</summary>
    Task<PatientImportResultDto> ImportAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Patient import from a clinic's old spreadsheet (CSV or Excel). Every row goes through the same rules as the
/// patient form; existing patients (same cédula, or same name and phone) are never created twice.
/// </summary>
public sealed class PatientImportService(
    ITabularFileReader reader,
    IPatientRepository patients,
    IRepository<InsuranceProvider> insuranceProviders,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IPatientImportService
{
    private sealed record Row(ImportRowDto Dto, SavePatientRequest? Request, ValidPatientDetails? Details, Guid? ProviderId);

    public async Task<PatientImportPreviewDto> PreviewAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var (columns, rows) = await CheckAsync(content, fileName, cancellationToken).ConfigureAwait(false);
        return new PatientImportPreviewDto(
            Path.GetFileName(fileName),
            columns,
            rows.Count(r => r.Dto.Status == ImportRowStatus.Ready),
            rows.Count(r => r.Dto.Status == ImportRowStatus.Error),
            rows.Count(r => r.Dto.Status == ImportRowStatus.Duplicate),
            [.. rows.Select(r => r.Dto)]);
    }

    public async Task<PatientImportResultDto> ImportAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var (_, rows) = await CheckAsync(content, fileName, cancellationToken).ConfigureAwait(false);
        var ready = rows.Where(r => r.Dto.Status == ImportRowStatus.Ready).ToList();
        if (ready.Count == 0)
        {
            return new PatientImportResultDto(0, rows.Count, null, null);
        }

        var first = await patients.NextRecordNumberAsync(cancellationToken).ConfigureAwait(false);
        var today = ClinicClock.Today(timeProvider);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        for (var i = 0; i < ready.Count; i++)
        {
            var (_, request, details, providerId) = ready[i];
            var patient = new Patient(first + i, request!.FirstName, request.LastName);
            patient.SetDetails(details!.NationalId, request.BirthDate, details.Sex, request.Phone, request.Email, request.Address, details.EmergencyContact, today);
            patient.ChangeInsurance(providerId, request.PolicyNumber, now);
            await patients.AddAsync(patient, cancellationToken).ConfigureAwait(false);
        }

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return new PatientImportResultDto(
            ready.Count,
            rows.Count - ready.Count,
            Patient.FormatRecordNumber(first),
            Patient.FormatRecordNumber(first + ready.Count - 1));
    }

    private async Task<(IReadOnlyList<ImportColumnDto> Columns, List<Row> Rows)> CheckAsync(Stream content, string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(fileName);
        var file = Read(content, fileName);
        var columns = PatientImportColumns.Match(file.Headers);
        var fields = columns.Select(c => c.Field).ToList();
        var hasName = fields.Contains(PatientImportFields.FullName)
            || (fields.Contains(PatientImportFields.FirstName) && fields.Contains(PatientImportFields.LastName));
        if (!hasName || !fields.Contains(PatientImportFields.Phone))
        {
            throw new BusinessRuleException(
                PatientImportErrorCodes.MissingColumns,
                "The file needs the patient's name (full name, or first and last name) and phone columns.");
        }

        var keys = await patients.GetKeysAsync(cancellationToken).ConfigureAwait(false);
        var byNationalId = keys.Where(k => k.NationalId is not null).GroupBy(k => k.NationalId!).ToDictionary(g => g.Key, g => g.First().RecordNumber);
        var byNameAndPhone = keys.Where(k => k.Phone is not null).GroupBy(k => (k.SearchName, k.Phone!)).ToDictionary(g => g.Key, g => g.First().RecordNumber);
        var providers = (await insuranceProviders.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(p => p.IsActive)
            .GroupBy(p => PatientImportColumns.Key(p.Name))
            .ToDictionary(g => g.Key, g => g.First().Id);

        var today = ClinicClock.Today(timeProvider);
        var seenNationalIds = new HashSet<string>();
        var seenNamesAndPhones = new HashSet<(string, string)>();
        var rows = new List<Row>();
        foreach (var line in file.Rows)
        {
            string? Cell(string field)
            {
                var index = fields.IndexOf(field);
                return index >= 0 && index < line.Cells.Count ? PatientImportColumns.Clean(line.Cells[index]) : null;
            }

            var (request, errors, insurance, providerId) = ToRequest(Cell, providers);
            // The form's rules run even when the row already has problems, so the clinic sees them all at once.
            errors.AddRange(PatientValidation.Problems(request, today, out var details).Where(code => !errors.Contains(code)));

            string? existing = null;
            if (errors.Count == 0)
            {
                var name = SearchText.Normalize($"{request.FirstName} {request.LastName}");
                var phone = PhoneNumber.Normalize(request.Phone)!;
                if (details!.NationalId is { } nationalId && byNationalId.TryGetValue(nationalId, out var byId))
                {
                    existing = Patient.FormatRecordNumber(byId);
                }
                else if (byNameAndPhone.TryGetValue((name, phone), out var byName))
                {
                    existing = Patient.FormatRecordNumber(byName);
                }
                else if ((details.NationalId is { } id && !seenNationalIds.Add(id)) || !seenNamesAndPhones.Add((name, phone)))
                {
                    errors.Add(ImportRowErrors.DuplicateInFile);
                }
            }

            var status = errors.Count > 0 ? ImportRowStatus.Error : existing is not null ? ImportRowStatus.Duplicate : ImportRowStatus.Ready;
            var dto = new ImportRowDto(
                line.Line,
                $"{request.FirstName} {request.LastName}".Trim(),
                request.NationalId,
                request.Phone,
                request.BirthDate,
                insurance,
                status,
                errors,
                existing);
            rows.Add(new Row(dto, status == ImportRowStatus.Ready ? request : null, details, providerId));
        }

        return (columns, rows);
    }

    private TabularFile Read(Stream content, string fileName)
    {
        try
        {
            return reader.Read(content, fileName, PatientImportLimits.MaxRows);
        }
        catch (TabularFileException e)
        {
            var code = e.Problem switch
            {
                TabularFileProblem.UnsupportedType => PatientImportErrorCodes.UnsupportedFile,
                TabularFileProblem.Empty => PatientImportErrorCodes.EmptyFile,
                TabularFileProblem.TooManyRows => PatientImportErrorCodes.TooManyRows,
                _ => PatientImportErrorCodes.UnreadableFile,
            };
            throw new BusinessRuleException(code, e.Message);
        }
    }

    /// <summary>The row as a patient form, with the problems found before the form's own rules.</summary>
    private static (SavePatientRequest Request, List<string> Errors, string? Insurance, Guid? ProviderId) ToRequest(
        Func<string, string?> cell,
        Dictionary<string, Guid> providers)
    {
        var errors = new List<string>();
        var firstName = cell(PatientImportFields.FirstName);
        var lastName = cell(PatientImportFields.LastName);
        if ((firstName is null || lastName is null) && cell(PatientImportFields.FullName) is { } fullName)
        {
            var parts = fullName.Split(' ', 2);
            (firstName, lastName) = (parts[0], parts.Length > 1 ? parts[1] : null);
        }

        if (!PatientImportColumns.TryDate(cell(PatientImportFields.BirthDate), out var birthDate))
        {
            errors.Add(PatientErrorCodes.InvalidBirthDate);
        }

        var request = new SavePatientRequest
        {
            FirstName = firstName ?? string.Empty,
            LastName = lastName ?? string.Empty,
            NationalId = PatientImportColumns.NationalId(cell(PatientImportFields.NationalId)),
            BirthDate = birthDate,
            Sex = PatientImportColumns.Sex(cell(PatientImportFields.Sex)),
            Phone = cell(PatientImportFields.Phone) ?? string.Empty,
            Email = cell(PatientImportFields.Email),
            Address = cell(PatientImportFields.Address),
            EmergencyContactName = cell(PatientImportFields.EmergencyContactName),
            EmergencyContactRelationship = cell(PatientImportFields.EmergencyContactRelationship),
            EmergencyContactPhone = cell(PatientImportFields.EmergencyContactPhone),
            PolicyNumber = cell(PatientImportFields.PolicyNumber),
        };

        if (firstName is null || lastName is null)
        {
            errors.Insert(0, ImportRowErrors.MissingName);
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        foreach (var member in results.Select(r => r.MemberNames.FirstOrDefault()))
        {
            var code = member switch
            {
                nameof(SavePatientRequest.Email) => ImportRowErrors.InvalidEmail,
                nameof(SavePatientRequest.FirstName) or nameof(SavePatientRequest.LastName) when firstName is null || lastName is null => null,
                nameof(SavePatientRequest.Phone) when request.Phone.Length == 0 => null,
                _ => ImportRowErrors.TooLong,
            };
            if (code is not null && !errors.Contains(code))
            {
                errors.Add(code);
            }
        }

        var insurance = cell(PatientImportFields.Insurance);
        Guid? providerId = null;
        if (!PatientImportColumns.IsNoInsurance(insurance))
        {
            if (providers.TryGetValue(PatientImportColumns.Key(insurance!), out var id))
            {
                providerId = id;
            }
            else
            {
                errors.Add(ImportRowErrors.UnknownInsurance);
            }
        }

        return (request, errors, insurance, providerId);
    }
}
