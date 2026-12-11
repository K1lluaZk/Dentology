using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Patients;

public interface IPatientService
{
    Task<PagedResult<PatientListItemDto>> SearchAsync(
        string? text,
        Guid? insuranceProviderId,
        bool withoutInsurance,
        int page,
        int pageSize,
        bool withMedicalAlerts = false,
        CancellationToken cancellationToken = default);

    Task<PatientDto> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PatientDto> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken = default);

    Task<PatientDto> UpdateAsync(Guid id, SavePatientRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Patients of the current clinic: register, edit, search. Patients are never deleted.</summary>
public sealed class PatientService(
    IPatientRepository patients,
    IRepository<InsuranceProvider> insuranceProviders,
    IMedicalRecordRepository medicalRecords,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IPatientService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public async Task<PagedResult<PatientListItemDto>> SearchAsync(
        string? text,
        Guid? insuranceProviderId,
        bool withoutInsurance,
        int page,
        int pageSize,
        bool withMedicalAlerts = false,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        var (items, total) = await patients
            .SearchAsync(new PatientSearch(text, insuranceProviderId, withoutInsurance, page, pageSize, withMedicalAlerts), cancellationToken)
            .ConfigureAwait(false);
        var alerts = await medicalRecords.CountActiveAlertsAsync(items.Select(p => p.Id), cancellationToken).ConfigureAwait(false);

        var today = ClinicClock.Today(timeProvider);
        return new PagedResult<PatientListItemDto>(
            [.. items.Select(p => p.ToListItem(today, alerts.GetValueOrDefault(p.Id)))],
            total,
            page,
            pageSize);
    }

    public async Task<PatientDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => (await FindAsync(id, cancellationToken).ConfigureAwait(false)).ToDto(ClinicClock.Today(timeProvider));

    public async Task<PatientDto> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var details = Validate(request);
        await EnsureNationalIdIsFreeAsync(details.NationalId, null, cancellationToken).ConfigureAwait(false);
        var provider = await ResolveProviderAsync(request.InsuranceProviderId, currentProviderId: null, cancellationToken)
            .ConfigureAwait(false);

        var recordNumber = await patients.NextRecordNumberAsync(cancellationToken).ConfigureAwait(false);
        var patient = new Patient(recordNumber, request.FirstName, request.LastName);
        Apply(patient, request, details);
        patient.ChangeInsurance(provider?.Id, request.PolicyNumber, UtcNow());

        await patients.AddAsync(patient, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(patient.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PatientDto> UpdateAsync(Guid id, SavePatientRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        var details = Validate(request);
        await EnsureNationalIdIsFreeAsync(details.NationalId, id, cancellationToken).ConfigureAwait(false);
        var provider = await ResolveProviderAsync(
            request.InsuranceProviderId,
            patient.CurrentInsurance?.InsuranceProviderId,
            cancellationToken).ConfigureAwait(false);

        patient.SetName(request.FirstName, request.LastName);
        Apply(patient, request, details);
        patient.ChangeInsurance(provider?.Id, request.PolicyNumber, UtcNow());

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    private sealed record ValidDetails(string? NationalId, Sex? Sex, EmergencyContact? EmergencyContact);

    /// <summary>Checks the fields the domain would reject, so the client gets a precise error code.</summary>
    private ValidDetails Validate(SavePatientRequest request)
    {
        if (!NationalId.IsValid(request.NationalId))
        {
            throw new BusinessRuleException(PatientErrorCodes.InvalidNationalId, "A cédula has 11 digits (000-0000000-0).");
        }

        if (string.IsNullOrWhiteSpace(request.Phone) || !PhoneNumber.IsValid(request.Phone))
        {
            throw new BusinessRuleException(PatientErrorCodes.InvalidPhone, "A phone number has 10 digits (809-555-0118).");
        }

        var today = ClinicClock.Today(timeProvider);
        if (request.BirthDate is { } birth && (birth > today || birth < today.AddYears(-130)))
        {
            throw new BusinessRuleException(PatientErrorCodes.InvalidBirthDate, "The birth date is out of range.");
        }

        Sex? sex = null;
        if (!string.IsNullOrEmpty(request.Sex))
        {
            sex = Enum.GetNames<Sex>().Contains(request.Sex)
                ? Enum.Parse<Sex>(request.Sex)
                : throw new BusinessRuleException(PatientErrorCodes.InvalidSex, $"Unknown sex '{request.Sex}'.");
        }

        EmergencyContact? contact = null;
        var hasName = !string.IsNullOrWhiteSpace(request.EmergencyContactName);
        var hasPhone = !string.IsNullOrWhiteSpace(request.EmergencyContactPhone);
        if (hasName || hasPhone || !string.IsNullOrWhiteSpace(request.EmergencyContactRelationship))
        {
            if (!hasName || !hasPhone || !PhoneNumber.IsValid(request.EmergencyContactPhone))
            {
                throw new BusinessRuleException(
                    PatientErrorCodes.IncompleteEmergencyContact,
                    "The emergency contact needs a name and a valid phone.");
            }

            contact = new EmergencyContact(request.EmergencyContactName!, request.EmergencyContactRelationship, request.EmergencyContactPhone!);
        }

        return new ValidDetails(NationalId.Normalize(request.NationalId), sex, contact);
    }

    private void Apply(Patient patient, SavePatientRequest request, ValidDetails details)
        => patient.SetDetails(
            details.NationalId,
            request.BirthDate,
            details.Sex,
            request.Phone,
            request.Email,
            request.Address,
            details.EmergencyContact,
            ClinicClock.Today(timeProvider));

    private async Task EnsureNationalIdIsFreeAsync(string? nationalId, Guid? exceptPatientId, CancellationToken cancellationToken)
    {
        if (nationalId is null)
        {
            return;
        }

        var existing = await patients.FindByNationalIdAsync(nationalId, exceptPatientId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            throw new NationalIdTakenException(existing.Id, Patient.FormatRecordNumber(existing.RecordNumber));
        }
    }

    /// <summary>
    /// The chosen insurer must belong to the clinic. An inactive insurer can stay on a patient who
    /// already has it, but cannot be newly assigned.
    /// </summary>
    private async Task<InsuranceProvider?> ResolveProviderAsync(Guid? providerId, Guid? currentProviderId, CancellationToken cancellationToken)
    {
        if (providerId is not { } id)
        {
            return null;
        }

        var provider = await insuranceProviders.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (provider is null || (!provider.IsActive && id != currentProviderId))
        {
            throw new BusinessRuleException(PatientErrorCodes.InvalidInsuranceProvider, "The insurance provider is not available.");
        }

        return provider;
    }

    private async Task<Patient> FindAsync(Guid id, CancellationToken cancellationToken)
        => await patients.GetWithInsuranceAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Patient), id);

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;
}
