using System.Globalization;

namespace Dentology.Client.Features.Billing;

/// <summary>Amounts as the clinic reads them: "RD$ 3,500.00".</summary>
public static class Money
{
    public static string Format(decimal amount)
        => (amount < 0 ? "−" : string.Empty) + "RD$ " + Math.Abs(amount).ToString("#,##0.00", CultureInfo.InvariantCulture);

    /// <summary>A typed amount ("3,500.50", "3500", "3500.5"); null when it is not a valid amount of money.</summary>
    public static decimal? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = text.Replace("RD$", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal).Trim();
        return decimal.TryParse(clean, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && decimal.Round(value, 2) == value
            ? value
            : null;
    }
}
