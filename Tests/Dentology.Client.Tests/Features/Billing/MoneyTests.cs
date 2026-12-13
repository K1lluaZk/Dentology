using Dentology.Client.Features.Billing;

namespace Dentology.Client.Tests.Features.Billing;

public class MoneyTests
{
    [Theory]
    [InlineData("3500", 3500)]
    [InlineData("3,500.50", 3500.50)]
    [InlineData(" RD$ 1,200.5 ", 1200.5)]
    [InlineData("0", 0)]
    public void Parse_ReadsTypedAmounts(string text, decimal expected) => Assert.Equal(expected, Money.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("12.345")]
    [InlineData("1e3")]
    public void Parse_RejectsWhatIsNotMoney(string? text) => Assert.Null(Money.Parse(text));

    [Theory]
    [InlineData(3500, "RD$ 3,500.00")]
    [InlineData(0.5, "RD$ 0.50")]
    [InlineData(-200, "−RD$ 200.00")]
    public void Format_UsesTheClinicStyle(decimal amount, string expected) => Assert.Equal(expected, Money.Format(amount));
}
