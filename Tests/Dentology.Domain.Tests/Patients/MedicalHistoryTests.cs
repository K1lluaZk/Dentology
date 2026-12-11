using Dentology.Domain.Patients;

namespace Dentology.Domain.Tests.Patients;

public class MedicalHistoryTests
{
    private static readonly Guid PatientId = Guid.NewGuid();

    private static MedicalHistoryContent Answers(string? medications = "Warfarina 5 mg") =>
        new("Ninguna", medications, "Penicilina", null, false, "Bruxismo", null);

    [Fact]
    public void First_IsVersionOne_WithTrimmedAnswers()
    {
        var first = MedicalHistory.Next(PatientId, null, new MedicalHistoryContent(" Asma ", "  ", null, null, null, null, ""))!;

        Assert.Equal(1, first.Version);
        Assert.Equal(PatientId, first.PatientId);
        Assert.Equal("Asma", first.Diseases);
        Assert.Null(first.Medications);
        Assert.Null(first.Notes);
    }

    [Fact]
    public void Change_AddsTheNextVersion_AndKeepsThePreviousOne()
    {
        var first = MedicalHistory.Next(PatientId, null, Answers())!;

        var second = MedicalHistory.Next(PatientId, first, Answers("Ninguno"))!;

        Assert.Equal(2, second.Version);
        Assert.Equal("Ninguno", second.Medications);
        Assert.Equal("Warfarina 5 mg", first.Medications);
    }

    [Fact]
    public void SameAnswers_AddNoVersion()
    {
        var first = MedicalHistory.Next(PatientId, null, Answers())!;

        Assert.Null(MedicalHistory.Next(PatientId, first, Answers() with { Habits = " Bruxismo " }));
    }

    [Fact]
    public void PregnancyChange_IsAChange()
    {
        var first = MedicalHistory.Next(PatientId, null, Answers())!;

        Assert.NotNull(MedicalHistory.Next(PatientId, first, Answers() with { IsPregnant = true }));
    }

    [Fact]
    public void TooLongAnswer_IsRejected()
        => Assert.Throws<ArgumentException>(() =>
            MedicalHistory.Next(PatientId, null, Answers() with { Notes = new string('x', MedicalHistoryContent.MaxLength + 1) }));

    [Fact]
    public void VersionOfAnotherPatient_IsRejected()
    {
        var other = MedicalHistory.Next(Guid.NewGuid(), null, Answers())!;

        Assert.Throws<ArgumentException>(() => MedicalHistory.Next(PatientId, other, Answers("Ninguno")));
    }
}
