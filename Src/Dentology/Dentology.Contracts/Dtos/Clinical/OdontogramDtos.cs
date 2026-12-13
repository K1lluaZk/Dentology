using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Clinical;

/// <summary>Which teeth the chart shows, as the API names it.</summary>
public static class Dentitions
{
    public const string Permanent = "Permanent";
    public const string Primary = "Primary";
    public const string Mixed = "Mixed";

    public static readonly IReadOnlyList<string> All = [Permanent, Primary, Mixed];
}

/// <summary>Conditions marked on a tooth, as the API names them.</summary>
public static class ToothConditionNames
{
    public const string Caries = "Caries";
    public const string Filling = "Filling";
    public const string Sealant = "Sealant";
    public const string Fracture = "Fracture";
    public const string Crown = "Crown";
    public const string RootCanal = "RootCanal";
    public const string Implant = "Implant";
    public const string Missing = "Missing";
    public const string Extraction = "Extraction";
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> All =
        [Caries, Filling, Sealant, Fracture, Crown, RootCanal, Implant, Missing, Extraction, Other];

    /// <summary>Marked on surfaces (required).</summary>
    public static bool NeedsSurfaces(string condition) => condition is Caries or Filling or Sealant;

    /// <summary>Marked on the whole tooth (no surfaces).</summary>
    public static bool IsWholeTooth(string condition) => condition is Crown or RootCanal or Implant or Missing or Extraction;

    /// <summary>The status a new mark of this condition usually has: things to treat are findings, the rest done.</summary>
    public static string DefaultStatus(string condition)
        => condition is Caries or Fracture or Extraction ? MarkStatuses.Finding : MarkStatuses.Done;
}

/// <summary>Red: still to treat. Blue: already done.</summary>
public static class MarkStatuses
{
    public const string Finding = "Finding";
    public const string Done = "Done";

    public static readonly IReadOnlyList<string> All = [Finding, Done];
}

/// <summary>One mark of the chart. <c>Surfaces</c> are letters M, O, D, V, L; null for the whole tooth.</summary>
public sealed record ToothMarkDto(int Tooth, string? Surfaces, string Condition, string Status, string? Note);

/// <summary>
/// A version of the patient's odontogram. <c>Version</c> 0 is the empty chart (nothing charted yet).
/// <c>RecordedAt</c> is UTC.
/// </summary>
public sealed record OdontogramDto(
    Guid PatientId,
    int Version,
    int LatestVersion,
    DateTime? RecordedAt,
    string? RecordedBy,
    string Dentition,
    Guid? AppointmentId,
    string? Note,
    IReadOnlyList<ToothMarkDto> Marks);

/// <summary>One saved version, for the history list. <c>RecordedAt</c> is UTC.</summary>
public sealed record OdontogramVersionDto(int Version, DateTime RecordedAt, string? RecordedBy, string? Note, int Findings, int Done);

public sealed class ToothMarkRequest
{
    /// <summary>FDI number (11–48 permanent, 51–85 primary).</summary>
    [Range(11, 85)]
    public int Tooth { get; set; }

    /// <summary>Letters M, O, D, V, L; null for whole-tooth conditions.</summary>
    [MaxLength(10)]
    public string? Surfaces { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(16)]
    public string Condition { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    [MaxLength(16)]
    public string Status { get; set; } = MarkStatuses.Finding;

    [MaxLength(200)]
    public string? Note { get; set; }
}

/// <summary>Saves the whole chart as the next version. <c>BaseVersion</c> is the version the screen loaded.</summary>
public sealed class SaveOdontogramRequest
{
    [Range(0, int.MaxValue)]
    public int BaseVersion { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(16)]
    public string Dentition { get; set; } = Dentitions.Permanent;

    [MaxLength(300)]
    public List<ToothMarkRequest> Marks { get; set; } = [];

    /// <summary>The visit it is charted in (optional; must be this patient's).</summary>
    public Guid? AppointmentId { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }
}

public static class OdontogramErrorCodes
{
    /// <summary>Someone saved a newer version after this screen loaded the chart.</summary>
    public const string Outdated = "odontogram_outdated";

    public const string InvalidDentition = "invalid_dentition";

    public const string InvalidCondition = "invalid_mark_condition";

    public const string InvalidStatus = "invalid_mark_status";

    /// <summary>The same condition and status twice on one tooth.</summary>
    public const string DuplicateMark = "duplicate_mark";

    /// <summary>A missing tooth has no other marks.</summary>
    public const string MissingToothMarked = "missing_tooth_marked";

    /// <summary>The appointment is not this patient's.</summary>
    public const string InvalidAppointment = "invalid_appointment";
}
