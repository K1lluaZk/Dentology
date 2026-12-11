using Dentology.Client.Features.Patients;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientFormValidatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private static SavePatientRequest Valid() => new() { FirstName = "Carla", LastName = "Méndez", Phone = "809-555-0150" };

    [Fact]
    public void ValidForm_HasNoErrors() => Assert.Empty(PatientFormValidator.Validate(Valid(), Today));

    [Theory]
    [InlineData("8095550150")]
    [InlineData("(809) 555-0150")]
    [InlineData("+1 809 555 0150")]
    [InlineData("1-809-555-0150")]
    public void AcceptsCommonPhoneFormats(string phone)
    {
        var form = Valid();
        form.Phone = phone;

        Assert.Empty(PatientFormValidator.Validate(form, Today));
    }

    [Theory]
    [InlineData("")]
    [InlineData("555-0150")]
    [InlineData("809-555-01500")]
    [InlineData("809-ABC-0150")]
    public void RejectsBadPhones(string phone)
    {
        var form = Valid();
        form.Phone = phone;

        Assert.Equal("PatientForm_Error_Phone", PatientFormValidator.Validate(form, Today)[nameof(form.Phone)]);
    }

    [Theory]
    [InlineData("001-0000000-1", true)]
    [InlineData("00100000001", true)]
    [InlineData("001-000000-1", false)]
    [InlineData("+1-0000000-11", false)]
    public void NationalId_NeedsElevenDigits(string nationalId, bool valid)
    {
        var form = Valid();
        form.NationalId = nationalId;

        Assert.Equal(valid, !PatientFormValidator.Validate(form, Today).ContainsKey(nameof(form.NationalId)));
    }

    [Fact]
    public void MissingNames_AreReported()
    {
        var form = Valid();
        form.FirstName = " ";
        form.LastName = string.Empty;

        var errors = PatientFormValidator.Validate(form, Today);

        Assert.Equal("PatientForm_Error_FirstName", errors[nameof(form.FirstName)]);
        Assert.Equal("PatientForm_Error_LastName", errors[nameof(form.LastName)]);
    }

    [Fact]
    public void BadEmail_IsReported()
    {
        var form = Valid();
        form.Email = "no-es-correo";

        Assert.Equal("PatientForm_Error_Email", PatientFormValidator.Validate(form, Today)[nameof(form.Email)]);
    }

    [Theory]
    [InlineData(2026, 12, 12, false)]
    [InlineData(2026, 12, 11, true)]
    [InlineData(1896, 12, 11, true)]
    [InlineData(1896, 12, 10, false)]
    public void BirthDate_CannotBeInTheFuture_OrTooOld(int year, int month, int day, bool valid)
    {
        var form = Valid();
        form.BirthDate = new DateOnly(year, month, day);

        Assert.Equal(valid, !PatientFormValidator.Validate(form, Today).ContainsKey(nameof(form.BirthDate)));
    }

    [Fact]
    public void EmergencyContact_NeedsNameAndPhone_OnceStarted()
    {
        var form = Valid();
        form.EmergencyContactRelationship = "Madre";

        var errors = PatientFormValidator.Validate(form, Today);

        Assert.Equal("PatientForm_Error_EmergencyName", errors[nameof(form.EmergencyContactName)]);
        Assert.Equal("PatientForm_Error_Phone", errors[nameof(form.EmergencyContactPhone)]);
    }
}
