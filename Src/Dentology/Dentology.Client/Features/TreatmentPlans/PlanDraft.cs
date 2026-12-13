using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Treatment;

namespace Dentology.Client.Features.TreatmentPlans;

/// <summary>
/// The plan the dentist edits: title, branch and phases of items. Items follow the catalog's charge unit like
/// note lines; adding one returns the resource key of the problem, or null. New items show the branch's price
/// (the API prices them again on save).
/// </summary>
public sealed class PlanDraft
{
    public const int MaxPhases = 10;
    public const int MaxItems = 100;

    private readonly string _saved;

    public PlanDraft(TreatmentPlanDto? plan, Guid branchId)
    {
        Version = plan?.Version ?? 0;
        Title = plan?.Title ?? string.Empty;
        BranchId = plan?.BranchId ?? branchId;
        if (plan is null)
        {
            Phases.Add(new Phase());
        }
        else
        {
            foreach (var phase in plan.Phases.OrderBy(p => p.Number))
            {
                var draft = new Phase { Name = phase.Name ?? string.Empty };
                draft.Items.AddRange(plan.Items.Where(i => i.Phase == phase.Number).Select(Item.From));
                Phases.Add(draft);
            }
        }

        _saved = Snapshot();
    }

    public sealed class Phase
    {
        public string Name { get; set; } = string.Empty;

        public List<Item> Items { get; } = [];

        public decimal Total => Items.Sum(i => i.Amount);
    }

    /// <summary>One item; <c>Surfaces</c> only on per-surface procedures (one unit per surface).</summary>
    public sealed record Item(Guid ProcedureId, string Code, string Name, int? Tooth, string? Surfaces, int Quantity, decimal UnitPrice, string? Note)
    {
        public static Item From(TreatmentPlanItemDto saved)
        {
            ArgumentNullException.ThrowIfNull(saved);
            return new(saved.ProcedureId, saved.Code, saved.Name, saved.Tooth, saved.Surfaces, saved.Surfaces is null ? saved.Quantity : 1, saved.UnitPrice, saved.Note);
        }

        public int Units => Surfaces?.Length ?? Quantity;

        public decimal Amount => UnitPrice * Units;

        /// <summary>"16 · MOD", "46" or "—".</summary>
        public string ToothText => Tooth is { } tooth
            ? tooth.ToString(System.Globalization.CultureInfo.InvariantCulture) + (Surfaces is null ? null : " · " + Surfaces)
            : "—";
    }

    public string Title { get; set; }

    public Guid BranchId { get; private set; }

    public List<Phase> Phases { get; } = [];

    /// <summary>The version it was loaded at (0 for a new plan).</summary>
    public int Version { get; }

    public bool IsDirty => Snapshot() != _saved;

    public int ItemCount => Phases.Sum(p => p.Items.Count);

    public decimal Total => Phases.Sum(p => p.Total);

    /// <summary>
    /// Adds an item to a phase. Per-tooth and per-surface procedures need a tooth; per-surface ones their
    /// surfaces; general ones a quantity of 1–32.
    /// </summary>
    public string? Add(int phase, ProcedureDto procedure, int? tooth, string? surfaces, int quantity, string? note)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        if (phase < 0 || phase >= Phases.Count)
        {
            return "Plan_Error_Phase";
        }

        if (ItemCount >= MaxItems)
        {
            return "Plan_Error_TooMany";
        }

        if (tooth is { } number && !NoteDraft.IsValidTooth(number))
        {
            return "Plan_Error_Tooth";
        }

        var letters = OdontogramDraft.Sorted(surfaces);
        switch (procedure.ChargeUnit)
        {
            case ChargeUnits.PerTooth or ChargeUnits.PerSurface when tooth is null:
                return "Plan_Error_ToothRequired";
            case ChargeUnits.PerSurface when letters is null:
                return "Plan_Error_Surfaces";
            case ChargeUnits.General when quantity is < 1 or > NoteDraft.MaxQuantity:
                return "Plan_Error_Quantity";
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Phases[phase].Items.Add(new Item(
            procedure.Id,
            procedure.Code,
            procedure.Name,
            tooth,
            procedure.ChargeUnit == ChargeUnits.PerSurface ? letters : null,
            procedure.ChargeUnit == ChargeUnits.General ? quantity : 1,
            procedure.PriceAt(BranchId),
            cleanNote));
        return null;
    }

    /// <summary>
    /// The one-click path: an odontogram finding becomes an item of the suggested procedure on its tooth (and its
    /// surfaces when the procedure is charged per surface).
    /// </summary>
    public string? AddFinding(int phase, ProcedureDto procedure, ToothMarkDto finding)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentNullException.ThrowIfNull(finding);
        return Add(phase, procedure, finding.Tooth, procedure.ChargeUnit == ChargeUnits.PerSurface ? finding.Surfaces : null, 1, finding.Note);
    }

    /// <summary>Whether a finding already has an item: same tooth, with a procedure suggested for its condition.</summary>
    public bool Covers(ToothMarkDto finding, IReadOnlyCollection<ProcedureDto> catalog)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(catalog);
        var treating = catalog.Where(p => p.SuggestedFor.Contains(finding.Condition)).Select(p => p.Id).ToHashSet();
        return Phases.SelectMany(p => p.Items).Any(i => i.Tooth == finding.Tooth && treating.Contains(i.ProcedureId));
    }

    public void Remove(Item item)
    {
        foreach (var phase in Phases)
        {
            if (phase.Items.Remove(item))
            {
                return;
            }
        }
    }

    public void Move(Item item, int toPhase)
    {
        if (toPhase < 0 || toPhase >= Phases.Count)
        {
            return;
        }

        Remove(item);
        Phases[toPhase].Items.Add(item);
    }

    public bool AddPhase()
    {
        if (Phases.Count >= MaxPhases)
        {
            return false;
        }

        Phases.Add(new Phase());
        return true;
    }

    /// <summary>Removes an empty phase (a plan keeps at least one).</summary>
    public bool RemovePhase(int index)
    {
        if (Phases.Count <= 1 || index < 0 || index >= Phases.Count || Phases[index].Items.Count > 0)
        {
            return false;
        }

        Phases.RemoveAt(index);
        return true;
    }

    /// <summary>Shows the new branch's prices on every item (the API prices them on save).</summary>
    public void SetBranch(Guid branchId, IReadOnlyCollection<ProcedureDto> catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        BranchId = branchId;
        foreach (var phase in Phases)
        {
            for (var i = 0; i < phase.Items.Count; i++)
            {
                var item = phase.Items[i];
                if (catalog.FirstOrDefault(p => p.Id == item.ProcedureId) is { } procedure)
                {
                    phase.Items[i] = item with { UnitPrice = procedure.PriceAt(branchId) };
                }
            }
        }
    }

    public SaveTreatmentPlanRequest ToRequest() => new()
    {
        BaseVersion = Version,
        BranchId = BranchId,
        Title = string.IsNullOrWhiteSpace(Title) ? null : Title.Trim(),
        Phases =
        [
            .. Phases.Select(p => new TreatmentPhaseRequest
            {
                Name = string.IsNullOrWhiteSpace(p.Name) ? null : p.Name.Trim(),
                Items = [.. p.Items.Select(i => new TreatmentPlanItemRequest { ProcedureId = i.ProcedureId, Tooth = i.Tooth, Surfaces = i.Surfaces, Quantity = i.Quantity, Note = i.Note })],
            }),
        ],
    };

    private string Snapshot()
        => string.Join(
            '\u001f',
            [
                Title.Trim(),
                BranchId.ToString(),
                .. Phases.Select(p => p.Name.Trim() + ":" + string.Join(';', p.Items.Select(i => $"{i.ProcedureId}/{i.Tooth}/{i.Surfaces}/{i.Quantity}/{i.Note}"))),
            ]);
}
