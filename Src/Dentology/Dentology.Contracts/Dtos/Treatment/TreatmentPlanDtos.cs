using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Treatment;

/// <summary>Plan statuses, as the API names them.</summary>
public static class TreatmentPlanStatuses
{
    public const string Draft = "Draft";
    public const string Approved = "Approved";
    public const string PartiallyApproved = "PartiallyApproved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
    public const string Completed = "Completed";

    public static readonly IReadOnlyList<string> All = [Draft, Approved, PartiallyApproved, Rejected, Cancelled, Completed];

    /// <summary>Draft or approved (wholly or in part): still in force.</summary>
    public static bool IsOpen(string status) => status is Draft or Approved or PartiallyApproved;

    /// <summary>Approved (whole or in part) with items still to do in a visit.</summary>
    public static bool IsActive(string status) => status is Approved or PartiallyApproved;
}

/// <summary>Item statuses, as the API names them.</summary>
public static class PlanItemStatuses
{
    public const string Proposed = "Proposed";
    public const string Approved = "Approved";
    public const string Declined = "Declined";
    public const string Done = "Done";
}

/// <summary>A phase of the plan; <c>Name</c> null shows as "Fase {Number}".</summary>
public sealed record TreatmentPhaseDto(int Number, string? Name);

/// <summary>
/// One priced item: code, name and the branch's price as the plan holds them (frozen once decided).
/// <c>Surfaces</c> ("MOD") only on per-surface items, whose <c>Quantity</c> is the number of surfaces.
/// </summary>
public sealed record TreatmentPlanItemDto(
    Guid Id,
    int Phase,
    Guid ProcedureId,
    string Code,
    string Name,
    int? Tooth,
    string? Surfaces,
    int Quantity,
    decimal UnitPrice,
    decimal Amount,
    string? Note,
    string Status)
{
    /// <summary>When the clinical note that did it was closed (UTC).</summary>
    public DateTime? DoneAt { get; init; }

    /// <summary>The appointment whose clinical note did it.</summary>
    public Guid? DoneInAppointmentId { get; init; }
}

/// <summary>A treatment plan with its phases and items. Times are UTC.</summary>
public sealed record TreatmentPlanDto(
    Guid Id,
    Guid PatientId,
    string Number,
    string? Title,
    string Status,
    int Version,
    Guid BranchId,
    string BranchName,
    Guid DentistId,
    string DentistName,
    DateTime CreatedAt,
    IReadOnlyList<TreatmentPhaseDto> Phases,
    IReadOnlyList<TreatmentPlanItemDto> Items,
    decimal Total,
    decimal ApprovedTotal,
    DateTime? DecidedAt,
    string? DecidedBy,
    string? DecisionNote,
    DateTime? CancelledAt)
{
    /// <summary>Items the patient accepted (approved or done).</summary>
    public int AcceptedCount { get; init; }

    public int DoneCount { get; init; }

    public decimal DoneTotal { get; init; }

    /// <summary>Done over accepted items, 0–100, rounded down.</summary>
    public int Progress { get; init; }

    /// <summary>When the last accepted item was done (UTC).</summary>
    public DateTime? CompletedAt { get; init; }
}

/// <summary>A plan in the patient's list. <c>CreatedAt</c> is UTC.</summary>
public sealed record TreatmentPlanSummaryDto(
    Guid Id,
    string Number,
    string? Title,
    string Status,
    DateTime CreatedAt,
    string DentistName,
    int Items,
    decimal Total,
    decimal ApprovedTotal)
{
    public int AcceptedCount { get; init; }

    public int DoneCount { get; init; }

    /// <summary>Done over accepted items, 0–100, rounded down.</summary>
    public int Progress { get; init; }
}

public sealed class TreatmentPlanItemRequest
{
    public Guid ProcedureId { get; set; }

    /// <summary>FDI number; required when the procedure is charged per tooth or surface.</summary>
    [Range(11, 85)]
    public int? Tooth { get; set; }

    /// <summary>Letters M, O, D, V, L; only on per-surface procedures.</summary>
    [MaxLength(10)]
    public string? Surfaces { get; set; }

    [Range(1, 32)]
    public int Quantity { get; set; } = 1;

    [MaxLength(200)]
    public string? Note { get; set; }
}

public sealed class TreatmentPhaseRequest
{
    [MaxLength(80)]
    public string? Name { get; set; }

    [MaxLength(100)]
    public List<TreatmentPlanItemRequest> Items { get; set; } = [];
}

/// <summary>
/// Creates a plan (<c>BaseVersion</c> 0) or saves its draft. Items are priced at <c>BranchId</c>
/// (the clinic's first branch when none is given).
/// </summary>
public sealed class SaveTreatmentPlanRequest
{
    [Range(0, int.MaxValue)]
    public int BaseVersion { get; set; }

    public Guid? BranchId { get; set; }

    [MaxLength(120)]
    public string? Title { get; set; }

    [MinLength(1)]
    [MaxLength(10)]
    public List<TreatmentPhaseRequest> Phases { get; set; } = [new()];
}

/// <summary>The patient approves these items (all of them, or part); the rest are declined.</summary>
public sealed class ApproveTreatmentPlanRequest
{
    [Range(1, int.MaxValue)]
    public int Version { get; set; }

    [MinLength(1)]
    [MaxLength(100)]
    public List<Guid> ItemIds { get; set; } = [];

    [MaxLength(300)]
    public string? Note { get; set; }
}

public sealed class RejectTreatmentPlanRequest
{
    [Range(1, int.MaxValue)]
    public int Version { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }
}

public sealed class CancelTreatmentPlanRequest
{
    [Range(1, int.MaxValue)]
    public int Version { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(300)]
    public string Reason { get; set; } = string.Empty;
}

public static class TreatmentPlanErrorCodes
{
    /// <summary>The plan changed after this screen loaded it.</summary>
    public const string Outdated = "treatment_plan_outdated";

    /// <summary>Only drafts are edited, approved or rejected.</summary>
    public const string NotDraft = "treatment_plan_not_draft";

    /// <summary>Rejected and cancelled plans are final.</summary>
    public const string Closed = "treatment_plan_closed";

    /// <summary>An empty plan cannot be approved.</summary>
    public const string Empty = "treatment_plan_empty";

    /// <summary>The approval names no item, or an item of another plan.</summary>
    public const string InvalidItems = "invalid_plan_items";

    /// <summary>A branch of another clinic.</summary>
    public const string InvalidBranch = "invalid_branch";

    /// <summary>Phases are 1 to 10; items at most 100.</summary>
    public const string InvalidPhases = "invalid_plan_phases";
}
