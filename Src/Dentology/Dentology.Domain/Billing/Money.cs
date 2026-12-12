namespace Dentology.Domain.Billing;

/// <summary>Amounts in pesos (RD$) with two decimals.</summary>
public static class Money
{
    public const decimal Max = 10_000_000m;

    public static bool IsValid(decimal amount) => amount is >= 0 and <= Max && decimal.Round(amount, 2) == amount;

    public static bool IsPositive(decimal amount) => amount > 0 && IsValid(amount);
}
