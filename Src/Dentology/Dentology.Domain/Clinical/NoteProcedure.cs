using Dentology.Domain.Treatment;

namespace Dentology.Domain.Clinical;

/// <summary>
/// A procedure done in the visit, as written on the note. Code, name and price (the branch's price) are copied from
/// the catalog when the line is saved, so later catalog changes never alter a note (or what was charged).
/// </summary>
public sealed class NoteProcedure
{
    public const int MaxQuantity = 32;

    private NoteProcedure()
    {
    }

    /// <summary>
    /// Follows the procedure's charge unit: general lines take an optional tooth and a quantity; per-tooth lines
    /// need a tooth (quantity 1); per-surface lines need a tooth and its surfaces, and their quantity is the number
    /// of surfaces.
    /// </summary>
    public NoteProcedure(Procedure procedure, Guid branchId, int? tooth, ToothSurfaces surfaces, int quantity)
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
        if ((surfaces & ~AllSurfaces) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(surfaces));
        }

        switch (procedure.ChargeUnit)
        {
            case ChargeUnit.General when surfaces != ToothSurfaces.None:
                throw new ArgumentException("Only per-surface procedures take surfaces.", nameof(surfaces));
            case ChargeUnit.PerTooth or ChargeUnit.PerSurface when tooth is null:
                throw new ArgumentException("This procedure is charged per tooth: name the tooth.", nameof(tooth));
            case ChargeUnit.PerTooth or ChargeUnit.PerSurface when quantity != 1:
                throw new ArgumentException("Per-tooth and per-surface lines are one tooth each.", nameof(quantity));
            case ChargeUnit.PerTooth when surfaces != ToothSurfaces.None:
                throw new ArgumentException("Only per-surface procedures take surfaces.", nameof(surfaces));
            case ChargeUnit.PerSurface when surfaces == ToothSurfaces.None:
                throw new ArgumentException("This procedure is charged per surface: mark the surfaces.", nameof(surfaces));
        }

        ProcedureId = procedure.Id;
        Code = procedure.Code;
        Name = procedure.Name;
        UnitPrice = procedure.PriceAt(branchId);
        Tooth = tooth;
        Surfaces = surfaces;
        Quantity = procedure.ChargeUnit == ChargeUnit.PerSurface ? ToothSurfaceCodes.Count(surfaces) : quantity;
    }

    /// <summary>
    /// The line of an approved plan item done in this visit: an exact copy of the item, at the price the patient
    /// approved (not today's catalog price).
    /// </summary>
    public static NoteProcedure FromPlanItem(TreatmentPlan plan, Guid itemId)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var item = plan.Items.FirstOrDefault(i => i.Id == itemId)
            ?? throw new ArgumentException("The item is not in the plan.", nameof(itemId));
        if (!plan.IsActive || item.Status != PlanItemStatus.Approved)
        {
            throw new InvalidOperationException("Only pending items of an approved plan are done in a visit.");
        }

        return new NoteProcedure
        {
            ProcedureId = item.ProcedureId,
            Code = item.Code,
            Name = item.Name,
            Tooth = item.Tooth,
            Surfaces = item.Surfaces,
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice,
            PlanId = plan.Id,
            PlanNumber = plan.Number,
            PlanItemId = item.Id,
        };
    }

    private const ToothSurfaces AllSurfaces =
        ToothSurfaces.Mesial | ToothSurfaces.Occlusal | ToothSurfaces.Distal | ToothSurfaces.Vestibular | ToothSurfaces.Lingual;

    public Guid ProcedureId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>FDI tooth number, or null when the procedure is not tied to one tooth.</summary>
    public int? Tooth { get; private set; }

    /// <summary>Surfaces treated (per-surface procedures only).</summary>
    public ToothSurfaces Surfaces { get; private set; }

    /// <summary>Units charged: the quantity, or the number of surfaces of a per-surface line.</summary>
    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>The treatment plan whose item this line does, when it comes from a plan.</summary>
    public Guid? PlanId { get; private set; }

    /// <summary>The plan's number when the line was added (shown as PT-00001).</summary>
    public int? PlanNumber { get; private set; }

    public Guid? PlanItemId { get; private set; }

    public decimal Amount => UnitPrice * Quantity;
}
