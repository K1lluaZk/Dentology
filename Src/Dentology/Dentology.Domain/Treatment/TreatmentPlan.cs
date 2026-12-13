using Dentology.Domain.Clinical;
using Dentology.Domain.Core;

namespace Dentology.Domain.Treatment;

/// <summary>
/// Draft while the dentist builds it; the patient then approves all of it, part of it, or none (rejected).
/// An approved plan is completed once every approved item is done. Any open plan can be cancelled.
/// Rejected, completed and cancelled plans are final.
/// </summary>
public enum TreatmentPlanStatus
{
    Draft,
    Approved,
    PartiallyApproved,
    Rejected,
    Cancelled,
    Completed,
}

/// <summary>Proposed in the draft; approved or declined when the patient decides; done when a closed note did it.</summary>
public enum PlanItemStatus
{
    Proposed,
    Approved,
    Declined,
    Done,
}

/// <summary>A named group of items done in order (e.g. "Urgencia", "Restauradora").</summary>
public sealed class TreatmentPhase
{
    public const int NameMaxLength = 80;

    private TreatmentPhase()
    {
    }

    public TreatmentPhase(int number, string? name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, TreatmentPlan.MaxPhases);
        var clean = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clean?.Length ?? 0, NameMaxLength, nameof(name));
        Number = number;
        Name = clean;
    }

    public int Number { get; private set; }

    /// <summary>Null shows as "Fase {Number}".</summary>
    public string? Name { get; private set; }
}

/// <summary>
/// One priced line of the plan: the catalog's code, name and the branch's price when it was last saved as a
/// draft. Approval freezes it: later price changes never reach an approved plan.
/// </summary>
public sealed class TreatmentPlanItem
{
    public const int NoteMaxLength = 200;

    private TreatmentPlanItem()
    {
    }

    /// <param name="line">A priced line, built with the same rules as a clinical note line.</param>
    public TreatmentPlanItem(int phase, NoteProcedure line, string? note)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentOutOfRangeException.ThrowIfLessThan(phase, 1);
        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clean?.Length ?? 0, NoteMaxLength, nameof(note));
        Phase = phase;
        ProcedureId = line.ProcedureId;
        Code = line.Code;
        Name = line.Name;
        Tooth = line.Tooth;
        Surfaces = line.Surfaces;
        Quantity = line.Quantity;
        UnitPrice = line.UnitPrice;
        Note = clean;
        Status = PlanItemStatus.Proposed;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public int Phase { get; private set; }

    /// <summary>Order of the item in the plan (as the dentist listed them).</summary>
    public int Position { get; private set; }

    public Guid ProcedureId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int? Tooth { get; private set; }

    public ToothSurfaces Surfaces { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public string? Note { get; private set; }

    public PlanItemStatus Status { get; private set; }

    /// <summary>UTC time the note that did the item was closed.</summary>
    public DateTime? DoneAt { get; private set; }

    /// <summary>The appointment whose clinical note did the item.</summary>
    public Guid? DoneInAppointmentId { get; private set; }

    public decimal Amount => UnitPrice * Quantity;

    /// <summary>Approved or done: what the patient accepted.</summary>
    public bool IsAccepted => Status is PlanItemStatus.Approved or PlanItemStatus.Done;

    internal void PlaceAt(int position) => Position = position;

    internal void MarkDone(Guid appointmentId, DateTime utcNow)
    {
        Status = PlanItemStatus.Done;
        DoneAt = utcNow;
        DoneInAppointmentId = appointmentId;
    }

    internal void Decide(bool approved) => Status = approved ? PlanItemStatus.Approved : PlanItemStatus.Declined;
}

/// <summary>
/// A patient's treatment plan (work plan §10): items per tooth and surface, grouped in phases and priced at the
/// plan's branch. Its quote is presented to the patient, who approves it whole or in part.
/// </summary>
public sealed class TreatmentPlan : BaseEntity, IAuditedEntity
{
    public const int MaxPhases = 10;
    public const int MaxItems = 100;
    public const int TitleMaxLength = 120;
    public const int DecisionNoteMaxLength = 300;

    private readonly List<TreatmentPhase> _phases = [];
    private readonly List<TreatmentPlanItem> _items = [];

    private TreatmentPlan()
    {
    }

    public TreatmentPlan(Guid patientId, int number, Guid dentistId)
    {
        if (patientId == Guid.Empty || dentistId == Guid.Empty)
        {
            throw new ArgumentException("A plan belongs to a patient and a dentist.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        PatientId = patientId;
        Number = number;
        DentistId = dentistId;
        Status = TreatmentPlanStatus.Draft;
    }

    public Guid PatientId { get; private set; }

    /// <summary>Sequential per clinic, shown as PT-00001.</summary>
    public int Number { get; private set; }

    /// <summary>The dentist who wrote the plan.</summary>
    public Guid DentistId { get; private set; }

    /// <summary>The branch whose prices the plan uses.</summary>
    public Guid BranchId { get; private set; }

    public string? Title { get; private set; }

    public TreatmentPlanStatus Status { get; private set; }

    /// <summary>Goes up on every change, so a stale screen is refused.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<TreatmentPhase> Phases => _phases;

    public IReadOnlyList<TreatmentPlanItem> Items => _items;

    /// <summary>When the patient approved or rejected it, and who recorded it.</summary>
    public DateTime? DecidedAt { get; private set; }

    public Guid? DecidedBy { get; private set; }

    /// <summary>What the patient said (e.g. "aprueba la fase 1, la 2 la decide luego"); the cancel reason when cancelled.</summary>
    public string? DecisionNote { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    /// <summary>UTC time the last approved item was done.</summary>
    public DateTime? CompletedAt { get; private set; }

    public bool IsDraft => Status == TreatmentPlanStatus.Draft;

    public bool IsOpen => Status is TreatmentPlanStatus.Draft or TreatmentPlanStatus.Approved or TreatmentPlanStatus.PartiallyApproved;

    public decimal Total => _items.Sum(i => i.Amount);

    public decimal ApprovedTotal => _items.Where(i => i.IsAccepted).Sum(i => i.Amount);

    /// <summary>Approved by the patient and with work still to do: its pending items can be done in a visit.</summary>
    public bool IsActive => Status is TreatmentPlanStatus.Approved or TreatmentPlanStatus.PartiallyApproved;

    /// <summary>Items the patient accepted (approved or already done).</summary>
    public int AcceptedCount => _items.Count(i => i.IsAccepted);

    public int DoneCount => _items.Count(i => i.Status == PlanItemStatus.Done);

    public decimal DoneTotal => _items.Where(i => i.Status == PlanItemStatus.Done).Sum(i => i.Amount);

    /// <summary>
    /// Done items over accepted items, as a whole percentage rounded down (100 only when everything is done).
    /// 0 for a plan nobody accepted.
    /// </summary>
    public int Progress => AcceptedCount == 0 ? 0 : DoneCount * 100 / AcceptedCount;

    public static string FormatNumber(int number) => $"PT-{number:00000}";

    /// <summary>Replaces the draft's branch, title, phases and items (each item's phase must exist).</summary>
    public void Revise(Guid branchId, string? title, IReadOnlyList<TreatmentPhase> phases, IReadOnlyList<TreatmentPlanItem> items)
    {
        ArgumentNullException.ThrowIfNull(phases);
        ArgumentNullException.ThrowIfNull(items);
        EnsureDraft();
        if (branchId == Guid.Empty)
        {
            throw new ArgumentException("A plan is priced at a branch.", nameof(branchId));
        }

        if (phases.Count is 0 or > MaxPhases)
        {
            throw new ArgumentOutOfRangeException(nameof(phases), $"A plan has 1 to {MaxPhases} phases.");
        }

        if (!phases.Select(p => p.Number).SequenceEqual(Enumerable.Range(1, phases.Count)))
        {
            throw new ArgumentException("Phases are numbered 1, 2, 3… in order.", nameof(phases));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(items.Count, MaxItems, nameof(items));
        if (items.Any(i => i.Phase > phases.Count))
        {
            throw new ArgumentException("Every item belongs to one of the plan's phases.", nameof(items));
        }

        var cleanTitle = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanTitle?.Length ?? 0, TitleMaxLength, nameof(title));
        BranchId = branchId;
        Title = cleanTitle;
        _phases.Clear();
        _phases.AddRange(phases);
        _items.Clear();
        _items.AddRange(items);
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].PlaceAt(i + 1);
        }

        Version++;
    }

    /// <summary>
    /// The patient approves the listed items (at the prices of the quote); the rest are declined. All of them →
    /// Approved, some → PartiallyApproved.
    /// </summary>
    public void Approve(IReadOnlyCollection<Guid> itemIds, Guid decidedBy, string? note, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        EnsureDraft();
        if (_items.Count == 0)
        {
            throw new InvalidOperationException("An empty plan cannot be approved.");
        }

        if (itemIds.Count == 0 || itemIds.Any(id => _items.All(i => i.Id != id)))
        {
            throw new ArgumentException("Approve at least one of the plan's items.", nameof(itemIds));
        }

        foreach (var item in _items)
        {
            item.Decide(itemIds.Contains(item.Id));
        }

        Status = _items.All(i => i.Status == PlanItemStatus.Approved) ? TreatmentPlanStatus.Approved : TreatmentPlanStatus.PartiallyApproved;
        Decide(decidedBy, note, utcNow);
    }

    /// <summary>The patient declines the whole plan.</summary>
    public void Reject(Guid decidedBy, string? note, DateTime utcNow)
    {
        EnsureDraft();
        foreach (var item in _items)
        {
            item.Decide(approved: false);
        }

        Status = TreatmentPlanStatus.Rejected;
        Decide(decidedBy, note, utcNow);
    }

    /// <summary>Withdraws an open plan (e.g. replaced by a new one). Kept, never deleted.</summary>
    public void Cancel(string reason, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!IsOpen)
        {
            throw new InvalidOperationException($"A {Status} plan cannot be cancelled.");
        }

        CheckUtc(utcNow);
        var clean = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clean.Length, DecisionNoteMaxLength, nameof(reason));
        Status = TreatmentPlanStatus.Cancelled;
        CancelledAt = utcNow;
        DecisionNote = clean;
        Version++;
    }

    /// <summary>
    /// Marks approved items as done in the appointment whose note was closed, and completes the plan when no
    /// approved item is left. Only an active plan's approved items can be done.
    /// </summary>
    public void CompleteItems(IReadOnlyCollection<Guid> itemIds, Guid appointmentId, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (!IsActive)
        {
            throw new InvalidOperationException($"A {Status} plan has no items to do.");
        }

        CheckUtc(utcNow);
        if (itemIds.Count == 0 || appointmentId == Guid.Empty)
        {
            throw new ArgumentException("Name the items done and the appointment.", nameof(itemIds));
        }

        var items = itemIds.Distinct().Select(id => _items.FirstOrDefault(i => i.Id == id)).ToList();
        if (items.Any(i => i is not { Status: PlanItemStatus.Approved }))
        {
            throw new InvalidOperationException("Only approved items that are not done yet can be done.");
        }

        foreach (var item in items)
        {
            item!.MarkDone(appointmentId, utcNow);
        }

        if (_items.All(i => i.Status != PlanItemStatus.Approved))
        {
            Status = TreatmentPlanStatus.Completed;
            CompletedAt = utcNow;
        }

        Version++;
    }

    private void Decide(Guid decidedBy, string? note, DateTime utcNow)
    {
        CheckUtc(utcNow);
        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clean?.Length ?? 0, DecisionNoteMaxLength, nameof(note));
        DecidedAt = utcNow;
        DecidedBy = decidedBy;
        DecisionNote = clean;
        Version++;
    }

    private void EnsureDraft()
    {
        if (!IsDraft)
        {
            throw new InvalidOperationException($"The plan is {Status}: only drafts change.");
        }
    }

    private static void CheckUtc(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }
    }
}
