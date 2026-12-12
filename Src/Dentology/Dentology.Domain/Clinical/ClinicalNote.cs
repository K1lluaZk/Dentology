using Dentology.Domain.Core;
using Dentology.Domain.Scheduling;
using Dentology.Domain.StateMachines;

namespace Dentology.Domain.Clinical;

public enum ClinicalNoteStatus
{
    Draft,
    Closed,
}

/// <summary>
/// Nota clínica: what the dentist found and did in one appointment. It is a draft while the
/// appointment is in treatment; closing it freezes it and sends the appointment to billing
/// (InTreatment → PendingPayment). After that, corrections are only addenda.
/// </summary>
public sealed class ClinicalNote : BaseEntity, IAuditedEntity
{
    public const int MaxProcedures = 50;

    private readonly List<NoteProcedure> _procedures = [];
    private readonly List<ClinicalNoteAddendum> _addenda = [];

    private ClinicalNote()
    {
    }

    private ClinicalNote(Guid appointmentId, Guid patientId, Guid dentistId)
    {
        AppointmentId = appointmentId;
        PatientId = patientId;
        DentistId = dentistId;
        Status = ClinicalNoteStatus.Draft;
    }

    public Guid AppointmentId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>The appointment's dentist when the note was started.</summary>
    public Guid DentistId { get; private set; }

    public string? Reason { get; private set; }

    public string? Findings { get; private set; }

    public string? TreatmentDone { get; private set; }

    /// <summary>"Sin cargo": closed without billable procedures (e.g. a courtesy check-up).</summary>
    public bool NoCharge { get; private set; }

    public ClinicalNoteStatus Status { get; private set; }

    /// <summary>Starts at 1 and goes up on every save, so two screens cannot overwrite each other.</summary>
    public int Version { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime? ClosedAt { get; private set; }

    public Guid? ClosedBy { get; private set; }

    public IReadOnlyList<NoteProcedure> Procedures => _procedures;

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<ClinicalNoteAddendum> Addenda => _addenda;

    public bool IsClosed => Status == ClinicalNoteStatus.Closed;

    public decimal Total => _procedures.Sum(p => p.Amount);

    public ClinicalNoteContent Content => new(Reason, Findings, TreatmentDone);

    /// <summary>The note of an appointment in treatment, with its dentist.</summary>
    public static ClinicalNote Start(Appointment appointment)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (appointment.Status != AppointmentStatus.InTreatment || appointment.DentistId is not { } dentistId)
        {
            throw new InvalidOperationException("A clinical note is started for an appointment in treatment.");
        }

        return new ClinicalNote(appointment.Id, appointment.PatientId, dentistId) { ClinicId = appointment.ClinicId };
    }

    /// <summary>Replaces the draft's text and procedures. "No charge" and procedures exclude each other.</summary>
    public void SaveDraft(ClinicalNoteContent content, IReadOnlyList<NoteProcedure> procedures, bool noCharge)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(procedures);
        EnsureDraft();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(procedures.Count, MaxProcedures, nameof(procedures));
        if (noCharge && procedures.Count > 0)
        {
            throw new InvalidOperationException("A no-charge note has no procedures.");
        }

        var clean = content.Normalized();
        Reason = clean.Reason;
        Findings = clean.Findings;
        TreatmentDone = clean.TreatmentDone;
        NoCharge = noCharge;
        _procedures.Clear();
        _procedures.AddRange(procedures);
        Version++;
    }

    /// <summary>
    /// Closes the note and sends its appointment to billing. Needs what was done, and at least one
    /// procedure or "no charge". Returns the appointment's status history row.
    /// </summary>
    public AppointmentStatusHistory Close(Appointment appointment, Guid closedBy, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        EnsureDraft();
        if (appointment.Id != AppointmentId)
        {
            throw new ArgumentException("The note belongs to another appointment.", nameof(appointment));
        }

        if (!AppointmentStateMachine.CanChange(appointment.Status, AppointmentStatus.PendingPayment))
        {
            throw new InvalidOperationException("Only an appointment in treatment goes to billing.");
        }

        if (TreatmentDone is null)
        {
            throw new InvalidOperationException("Write what was done before closing the note.");
        }

        if (_procedures.Count == 0 && !NoCharge)
        {
            throw new InvalidOperationException("Closing needs at least one procedure or \"no charge\".");
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        Status = ClinicalNoteStatus.Closed;
        ClosedAt = utcNow;
        ClosedBy = closedBy;
        Version++;
        return appointment.SendToBilling(this, utcNow);
    }

    /// <summary>A correction after closing; the caller stores the returned row.</summary>
    public ClinicalNoteAddendum AddAddendum(string text, DateTime utcNow)
    {
        if (!IsClosed)
        {
            throw new InvalidOperationException("Addenda are added once the note is closed; edit the draft instead.");
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        var addendum = new ClinicalNoteAddendum(Id, text, utcNow) { ClinicId = ClinicId };
        _addenda.Add(addendum);
        return addendum;
    }

    private void EnsureDraft()
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("A closed note is not edited; add an addendum.");
        }
    }
}
