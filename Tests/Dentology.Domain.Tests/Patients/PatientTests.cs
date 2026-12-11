using Dentology.Domain.Patients;

namespace Dentology.Domain.Tests.Patients;

public class PatientTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void New_FormatsRecordNumber_AndBuildsSearchName()
    {
        var patient = new Patient(184, " Camila ", "Vargas Peña");

        Assert.Equal("HC-0184", Patient.FormatRecordNumber(patient.RecordNumber));
        Assert.Equal("Camila Vargas Peña", patient.FullName);
        Assert.Equal("CAMILA VARGAS PENA", patient.SearchName);
    }

    [Fact]
    public void SetDetails_NormalizesCedulaAndPhones()
    {
        var patient = new Patient(1, "Camila", "Vargas");

        patient.SetDetails("402-2345678-1", new DateOnly(1992, 3, 14), Sex.Female, "809-555-0118", null, null,
            new EmergencyContact("Rosa Vargas", "Madre", "809-555-0181"), Today);

        Assert.Equal("40223456781", patient.NationalId);
        Assert.Equal("8095550118", patient.Phone);
        Assert.Equal("8095550181", patient.EmergencyContact!.Phone);
    }

    [Fact]
    public void SetDetails_RejectsFutureBirthDate()
    {
        var patient = new Patient(1, "Camila", "Vargas");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            patient.SetDetails(null, Today.AddDays(1), null, "8095550118", null, null, null, Today));
    }

    [Theory]
    [InlineData(1992, 3, 14, 34)]
    [InlineData(1992, 12, 11, 34)]
    [InlineData(1992, 12, 12, 33)]
    public void AgeOn_CountsWholeYears(int year, int month, int day, int expected)
    {
        var patient = new Patient(1, "A", "B");
        patient.SetDetails(null, new DateOnly(year, month, day), null, "8095550118", null, null, null, Today);

        Assert.Equal(expected, patient.AgeOn(Today));
    }

    [Fact]
    public void ChangeInsurance_KeepsThePreviousCoverageAsHistory()
    {
        var patient = new Patient(1, "A", "B");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        patient.ChangeInsurance(first, "POL-1", Now);
        patient.ChangeInsurance(second, "POL-2", Now.AddDays(1));

        Assert.Equal(2, patient.Insurances.Count);
        Assert.Equal(Now.AddDays(1), patient.Insurances[0].EndedAt);
        Assert.Equal(second, patient.CurrentInsurance!.InsuranceProviderId);
    }

    [Fact]
    public void ChangeInsurance_ToNone_EndsTheCurrentCoverage()
    {
        var patient = new Patient(1, "A", "B");
        patient.ChangeInsurance(Guid.NewGuid(), null, Now);

        patient.ChangeInsurance(null, null, Now);

        Assert.Null(patient.CurrentInsurance);
        Assert.Single(patient.Insurances);
    }

    [Fact]
    public void ChangeInsurance_WithSameData_DoesNothing()
    {
        var patient = new Patient(1, "A", "B");
        var provider = Guid.NewGuid();
        patient.ChangeInsurance(provider, "POL-1", Now);

        patient.ChangeInsurance(provider, " POL-1 ", Now.AddDays(1));
        patient.ChangeInsurance(provider, "POL-1", Now.AddDays(1));

        Assert.Single(patient.Insurances);
        Assert.True(patient.Insurances[0].IsCurrent);
    }
}
