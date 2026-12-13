using Dentology.Domain.Core;

namespace Dentology.Domain.Clinical;

/// <summary>
/// A procedure of the clinic's catalog: category, how it is charged (per visit, tooth or surface), a base price
/// and optional prices per branch. Inactive procedures stay on past notes but cannot be added to new ones.
/// </summary>
public sealed class Procedure : BaseEntity, IAuditedEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 120;
    public const decimal MaxPrice = 10_000_000m;

    private readonly List<ProcedureBranchPrice> _branchPrices = [];

    private Procedure()
    {
    }

    public Procedure(
        string code,
        string name,
        decimal price,
        ProcedureCategory category = ProcedureCategory.Other,
        ChargeUnit chargeUnit = ChargeUnit.General)
        => Update(code, name, price, isActive: true, category, chargeUnit);

    /// <summary>Short code, upper case, unique per clinic (e.g. "RES-01").</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public ProcedureCategory Category { get; private set; }

    public ChargeUnit ChargeUnit { get; private set; }

    /// <summary>Base price in Dominican pesos (DOP), two decimals; per tooth or surface when the unit says so.</summary>
    public decimal Price { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Branches that charge a different price than <see cref="Price"/>.</summary>
    public IReadOnlyList<ProcedureBranchPrice> BranchPrices => _branchPrices;

    public void Update(
        string code,
        string name,
        decimal price,
        bool isActive,
        ProcedureCategory category,
        ChargeUnit chargeUnit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var cleanCode = NormalizeCode(code);
        var cleanName = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanCode.Length, CodeMaxLength, nameof(code));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanName.Length, NameMaxLength, nameof(name));
        CheckPrice(price);
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        if (!Enum.IsDefined(chargeUnit))
        {
            throw new ArgumentOutOfRangeException(nameof(chargeUnit));
        }

        Code = cleanCode;
        Name = cleanName;
        Price = price;
        IsActive = isActive;
        Category = category;
        ChargeUnit = chargeUnit;
    }

    /// <summary>
    /// Replaces the branch prices. A branch listed twice, or with the base price, is kept once / dropped:
    /// only real differences are stored.
    /// </summary>
    public void SetBranchPrices(IReadOnlyDictionary<Guid, decimal> prices)
    {
        ArgumentNullException.ThrowIfNull(prices);
        foreach (var price in prices.Values)
        {
            CheckPrice(price);
        }

        _branchPrices.Clear();
        _branchPrices.AddRange(prices
            .Where(p => p.Key != Guid.Empty && p.Value != Price)
            .OrderBy(p => p.Key)
            .Select(p => new ProcedureBranchPrice(p.Key, p.Value)));
    }

    /// <summary>
    /// Odontogram findings this procedure usually treats (e.g. a resin for caries): a finding of one of these
    /// conditions becomes a treatment-plan item of this procedure in one click.
    /// </summary>
    public IReadOnlyList<ToothCondition> SuggestedFor { get; private set; } = [];

    /// <summary>Replaces the conditions it is suggested for (each once, in the conditions' order).</summary>
    public void SetSuggestedFor(IEnumerable<ToothCondition> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        var list = conditions.Distinct().Order().ToList();
        if (list.Any(c => !Enum.IsDefined(c)))
        {
            throw new ArgumentOutOfRangeException(nameof(conditions));
        }

        SuggestedFor = list;
    }

    /// <summary>What the procedure costs at a branch: its own price, else the base price.</summary>
    public decimal PriceAt(Guid branchId)
        => _branchPrices.FirstOrDefault(p => p.BranchId == branchId)?.Price ?? Price;

    /// <summary>Codes compare trimmed and upper case.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }

    private static void CheckPrice(decimal price)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(price);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(price, MaxPrice);
        if (decimal.Round(price, 2) != price)
        {
            throw new ArgumentException("Prices have at most two decimals.", nameof(price));
        }
    }
}

/// <summary>The price a branch charges for a procedure, when it differs from the base price.</summary>
public sealed class ProcedureBranchPrice
{
    private ProcedureBranchPrice()
    {
    }

    internal ProcedureBranchPrice(Guid branchId, decimal price)
    {
        BranchId = branchId;
        Price = price;
    }

    public Guid BranchId { get; private set; }

    public decimal Price { get; private set; }
}
