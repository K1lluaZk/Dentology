using Dentology.Domain.Core;

namespace Dentology.Domain.Clinical;

/// <summary>
/// A procedure of the clinic's catalog (simple catalog, Sprint 6): one price for the whole clinic.
/// Inactive procedures stay on past notes but cannot be added to new ones.
/// </summary>
public sealed class Procedure : BaseEntity, IAuditedEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 120;
    public const decimal MaxPrice = 10_000_000m;

    private Procedure()
    {
    }

    public Procedure(string code, string name, decimal price)
        => Update(code, name, price, isActive: true);

    /// <summary>Short code, upper case, unique per clinic (e.g. "RES-01").</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Price in Dominican pesos (DOP), two decimals.</summary>
    public decimal Price { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string code, string name, decimal price, bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var cleanCode = NormalizeCode(code);
        var cleanName = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanCode.Length, CodeMaxLength, nameof(code));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanName.Length, NameMaxLength, nameof(name));
        ArgumentOutOfRangeException.ThrowIfNegative(price);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(price, MaxPrice);
        if (decimal.Round(price, 2) != price)
        {
            throw new ArgumentException("Prices have at most two decimals.", nameof(price));
        }

        Code = cleanCode;
        Name = cleanName;
        Price = price;
        IsActive = isActive;
    }

    /// <summary>Codes compare trimmed and upper case.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }
}
