namespace Dentology.Domain.Clinical;

/// <summary>Where a procedure sits in the catalog (used to group and filter it).</summary>
public enum ProcedureCategory
{
    Diagnostic,
    Preventive,
    Restorative,
    Endodontics,
    Periodontics,
    OralSurgery,
    Prosthodontics,
    Orthodontics,
    Cosmetic,
    Other,
}

/// <summary>How a procedure is priced on a clinical note.</summary>
public enum ChargeUnit
{
    /// <summary>Price per unit; the tooth is optional and the quantity free (consultation, x-ray, cleaning).</summary>
    General,

    /// <summary>Price per tooth: every line names one tooth (extraction, root canal, crown).</summary>
    PerTooth,

    /// <summary>Price per surface: every line names a tooth and its surfaces (filling).</summary>
    PerSurface,
}
