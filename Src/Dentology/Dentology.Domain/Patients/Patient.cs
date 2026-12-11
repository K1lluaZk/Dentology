using Dentology.Domain.Core;

namespace Dentology.Domain.Patients;

/// <summary>A patient of the clinic. Never deleted: clinical and financial history hangs from it.</summary>
public sealed class Patient : BaseEntity, IAuditedEntity
{
    private readonly List<PatientInsurance> _insurances = [];

    private Patient()
    {
    }

    public Patient(int recordNumber, string firstName, string lastName)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(recordNumber, 1);
        RecordNumber = recordNumber;
        SetName(firstName, lastName);
    }

    /// <summary>Clinical record number, sequential per clinic (shown as HC-0001).</summary>
    public int RecordNumber { get; private set; }

    public string FirstName { get; private set; } = string.Empty;

    public string LastName { get; private set; } = string.Empty;

    /// <summary>"FIRST LAST" without accents, for search.</summary>
    public string SearchName { get; private set; } = string.Empty;

    /// <summary>Cédula, 11 digits. Optional (minors, foreigners); unique per clinic when present.</summary>
    public string? NationalId { get; private set; }

    public DateOnly? BirthDate { get; private set; }

    public Sex? Sex { get; private set; }

    /// <summary>10 digits.</summary>
    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Address { get; private set; }

    public EmergencyContact? EmergencyContact { get; private set; }

    public IReadOnlyList<PatientInsurance> Insurances => _insurances;

    public PatientInsurance? CurrentInsurance => _insurances.FirstOrDefault(i => i.IsCurrent);

    public string FullName => $"{FirstName} {LastName}";

    public static string FormatRecordNumber(int recordNumber) => $"HC-{recordNumber:0000}";

    public void SetName(string firstName, string lastName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);
        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        SearchName = SearchText.Normalize(FullName);
    }

    /// <summary>Sets the contact and identity data. Throws on a malformed cédula, phone or birth date.</summary>
    public void SetDetails(
        string? nationalId,
        DateOnly? birthDate,
        Sex? sex,
        string? phone,
        string? email,
        string? address,
        EmergencyContact? emergencyContact,
        DateOnly today)
    {
        if (birthDate is { } date && (date > today || date < today.AddYears(-130)))
        {
            throw new ArgumentOutOfRangeException(nameof(birthDate), birthDate, "Birth date is out of range.");
        }

        NationalId = Patients.NationalId.Normalize(nationalId);
        BirthDate = birthDate;
        Sex = sex;
        Phone = PhoneNumber.Normalize(phone);
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        EmergencyContact = emergencyContact is null
            ? null
            : new EmergencyContact(
                emergencyContact.Name.Trim(),
                string.IsNullOrWhiteSpace(emergencyContact.Relationship) ? null : emergencyContact.Relationship.Trim(),
                PhoneNumber.Normalize(emergencyContact.Phone)
                    ?? throw new ArgumentException("The emergency contact needs a phone.", nameof(emergencyContact)));
    }

    /// <summary>Age in whole years on <paramref name="today"/>, or null without a birth date.</summary>
    public int? AgeOn(DateOnly today)
    {
        if (BirthDate is not { } birth)
        {
            return null;
        }

        var age = today.Year - birth.Year;
        return birth.AddYears(age) > today ? age - 1 : age;
    }

    /// <summary>
    /// Makes <paramref name="insuranceProviderId"/> the current coverage (null = no insurance, "Privado").
    /// The previous coverage is ended, not deleted. Same insurer and policy = no change.
    /// </summary>
    public void ChangeInsurance(Guid? insuranceProviderId, string? policyNumber, DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        var current = CurrentInsurance;
        var policy = string.IsNullOrWhiteSpace(policyNumber) ? null : policyNumber.Trim();
        if (current?.InsuranceProviderId == insuranceProviderId && current?.PolicyNumber == policy)
        {
            return;
        }

        if (current is null && insuranceProviderId is null)
        {
            return;
        }

        current?.End(utcNow);
        if (insuranceProviderId is { } providerId)
        {
            _insurances.Add(new PatientInsurance(Id, providerId, policy) { ClinicId = ClinicId });
        }
    }
}
