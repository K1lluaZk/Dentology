using Dentology.Domain.Patients;

namespace Dentology.Domain.Tests.Patients;

public class NationalIdAndPhoneTests
{
    [Theory]
    [InlineData("402-2345678-1", "40223456781")]
    [InlineData("40223456781", "40223456781")]
    [InlineData(" 402 2345678 1 ", "40223456781")]
    public void NationalId_IsStoredAsDigits(string input, string expected)
        => Assert.Equal(expected, NationalId.Normalize(input));

    [Theory]
    [InlineData("402-2345678")]
    [InlineData("402234567812")]
    [InlineData("4O2-2345678-1")]
    public void NationalId_RejectsWrongFormat(string input)
        => Assert.False(NationalId.IsValid(input));

    [Fact]
    public void NationalId_EmptyMeansNone()
    {
        Assert.Null(NationalId.Normalize("  "));
        Assert.True(NationalId.IsValid(null));
    }

    [Fact]
    public void NationalId_FormatsWithDashes()
        => Assert.Equal("402-2345678-1", NationalId.Format("40223456781"));

    [Theory]
    [InlineData("809-555-0118", "8095550118")]
    [InlineData("(829) 555 0173", "8295550173")]
    [InlineData("+1 849-555-0127", "8495550127")]
    public void Phone_IsStoredAsTenDigits(string input, string expected)
        => Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Theory]
    [InlineData("555-0118")]
    [InlineData("809-555-01189")]
    [InlineData("809-555-O118")]
    public void Phone_RejectsWrongFormat(string input)
        => Assert.False(PhoneNumber.IsValid(input));

    [Fact]
    public void Phone_FormatsWithDashes()
        => Assert.Equal("809-555-0118", PhoneNumber.Format("8095550118"));

    [Theory]
    [InlineData("Peña", "PENA")]
    [InlineData("  josé   RAMÍREZ ", "JOSE RAMIREZ")]
    [InlineData("Lucía", "LUCIA")]
    public void SearchText_IgnoresCaseAccentsAndExtraSpaces(string input, string expected)
        => Assert.Equal(expected, SearchText.Normalize(input));
}
