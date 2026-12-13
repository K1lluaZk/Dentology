using Dentology.Domain.Core;

namespace Dentology.Domain.Billing;

/// <summary>
/// Kinds of fiscal receipt (NCF) a clinic issues on its invoices, numbered as DGII names them (B01, B02…).
/// Credit notes (B04) are not issued yet.
/// </summary>
public enum FiscalReceiptType
{
    /// <summary>B01: for a customer that deducts it (needs the customer's RNC or cédula).</summary>
    CreditoFiscal = 1,

    /// <summary>B02: final consumer.</summary>
    Consumo = 2,

    /// <summary>B14: special tax regime (needs the customer's RNC).</summary>
    RegimenEspecial = 14,

    /// <summary>B15: government entities (needs the customer's RNC).</summary>
    Gubernamental = 15,
}

public static class FiscalReceiptTypes
{
    /// <summary>"B01", "B02"…: the series letter and the type.</summary>
    public static string Prefix(this FiscalReceiptType type) => $"B{(int)type:00}";

    /// <summary>Whether the invoice must name the customer and their RNC or cédula.</summary>
    public static bool NeedsCustomerTaxId(this FiscalReceiptType type) => type != FiscalReceiptType.Consumo;
}

/// <summary>
/// A range of NCF numbers DGII authorized for one receipt type (e.g. B02 00000001–00000500, valid until
/// 31/12/2027). Numbers are taken in order, one per invoice, in the same commit as the invoice: a failed invoice
/// takes nothing, so the sequence has no gaps; the invoice's unique NCF guards against duplicates and the
/// <see cref="Version"/> token against two cashiers taking the same number.
/// </summary>
public sealed class FiscalSequence : BaseEntity, IAuditedEntity
{
    /// <summary>NCF numbers have 8 digits.</summary>
    public const int MaxNumber = 99_999_999;

    private FiscalSequence()
    {
    }

    public FiscalSequence(FiscalReceiptType type, int from, int to, DateOnly expiresOn)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(from, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(to, MaxNumber);
        Type = type;
        From = from;
        To = to;
        Next = from;
        ExpiresOn = expiresOn;
        IsActive = true;
    }

    public FiscalReceiptType Type { get; private set; }

    public int From { get; private set; }

    public int To { get; private set; }

    /// <summary>The next number to use; past <see cref="To"/> when the range is used up.</summary>
    public int Next { get; private set; }

    /// <summary>Last day the range's numbers may be used (printed on the invoice as "válida hasta").</summary>
    public DateOnly ExpiresOn { get; private set; }

    /// <summary>False once the admin retires the range (e.g. replaced by a new authorization).</summary>
    public bool IsActive { get; private set; }

    /// <summary>Goes up with every number taken (optimistic concurrency).</summary>
    public int Version { get; private set; }

    public int Used => Next - From;

    public int Remaining => Math.Max(0, To - Next + 1);

    public bool IsExhausted => Next > To;

    public bool IsExpired(DateOnly today) => today > ExpiresOn;

    public bool IsUsable(DateOnly today) => IsActive && !IsExhausted && !IsExpired(today);

    /// <summary>Whether the two ranges share a number (same type only).</summary>
    public bool Overlaps(FiscalReceiptType type, int from, int to) => Type == type && from <= To && From <= to;

    public static string Format(FiscalReceiptType type, int number) => $"{type.Prefix()}{number:00000000}";

    /// <summary>Takes the next number as an NCF ("B0200000001").</summary>
    public string Take(DateOnly today)
    {
        if (!IsUsable(today))
        {
            throw new InvalidOperationException("The range is retired, used up or expired.");
        }

        var ncf = Format(Type, Next);
        Next++;
        Version++;
        return ncf;
    }

    public void Retire()
    {
        IsActive = false;
        Version++;
    }
}
