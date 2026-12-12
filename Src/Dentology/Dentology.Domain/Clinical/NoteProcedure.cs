namespace Dentology.Domain.Clinical;

/// <summary>
/// A procedure done in the visit, as written on the note. Code, name and price are copied from the
/// catalog when the line is saved, so later catalog changes never alter a note (or what was charged).
/// </summary>
public sealed class NoteProcedure
{
    public const int MaxQuantity = 32;

    private NoteProcedure()
    {
    }

    public NoteProcedure(Procedure procedure, int? tooth, int quantity)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        if (!procedure.IsActive)
        {
            throw new ArgumentException("Inactive procedures cannot be added to a note.", nameof(procedure));
        }

        if (tooth is { } number && !Dentology.Domain.Clinical.Tooth.IsValidFdi(number))
        {
            throw new ArgumentOutOfRangeException(nameof(tooth), "Teeth use FDI numbers (11–48, 51–85).");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, MaxQuantity);
        ProcedureId = procedure.Id;
        Code = procedure.Code;
        Name = procedure.Name;
        UnitPrice = procedure.Price;
        Tooth = tooth;
        Quantity = quantity;
    }

    public Guid ProcedureId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>FDI tooth number, or null when the procedure is not tied to one tooth.</summary>
    public int? Tooth { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Amount => UnitPrice * Quantity;
}
