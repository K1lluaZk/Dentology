using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Billing;

/// <summary>
/// What the patient owes for one procedure line of a closed clinical note. Code, name and price are the note's
/// snapshot. Payments reduce <see cref="Balance"/>; the charge itself never changes.
/// </summary>
public sealed class Charge : BaseEntity, IAuditedEntity
{
    private Charge()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid PatientId { get; private set; }

    public Guid AppointmentId { get; private set; }

    /// <summary>The appointment's branch (for local dates).</summary>
    public Guid BranchId { get; private set; }

    /// <summary>The appointment's number ("CT-0001" once formatted).</summary>
    public int AppointmentNumber { get; private set; }

    public Guid ClinicalNoteId { get; private set; }

    public Guid ProcedureId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public int? Tooth { get; private set; }

    /// <summary>Surfaces of a per-surface line.</summary>
    public ToothSurfaces Surfaces { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Amount { get; private set; }

    public decimal PaidAmount { get; private set; }

    /// <summary>When the note was closed (UTC).</summary>
    public DateTime ChargedAt { get; private set; }

    /// <summary>The valid invoice (NCF) that covers it, if any.</summary>
    public Guid? InvoiceId { get; private set; }

    public decimal Balance => Amount - PaidAmount;

    public bool IsPaid => Balance == 0;

    /// <summary>One charge per procedure line of a closed note; none for a "no charge" note.</summary>
    public static IReadOnlyList<Charge> ForClosedNote(ClinicalNote note, Appointment appointment)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(appointment);
        if (note.AppointmentId != appointment.Id)
        {
            throw new ArgumentException("The note belongs to another appointment.", nameof(appointment));
        }

        if (!note.IsClosed || note.ClosedAt is not { } closedAt)
        {
            throw new InvalidOperationException("Only a closed note is billed.");
        }

        return
        [
            .. note.Procedures.Select(line => new Charge
            {
                ClinicId = note.ClinicId,
                PatientId = note.PatientId,
                AppointmentId = note.AppointmentId,
                BranchId = appointment.BranchId,
                AppointmentNumber = appointment.Number,
                ClinicalNoteId = note.Id,
                ProcedureId = line.ProcedureId,
                Code = line.Code,
                Name = line.Name,
                Tooth = line.Tooth,
                Surfaces = line.Surfaces,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                Amount = line.Amount,
                ChargedAt = closedAt,
            }),
        ];
    }

    internal void MarkInvoiced(Guid? invoiceId) => InvoiceId = invoiceId;

    /// <summary>Gives back what a voided payment had covered.</summary>
    internal void Unpay(decimal amount)
    {
        if (amount <= 0 || amount > PaidAmount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A void gives back at most what was paid.");
        }

        PaidAmount -= amount;
    }

    internal void Pay(decimal amount)
    {
        if (amount <= 0 || amount > Balance)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A payment covers between one cent and the charge's balance.");
        }

        PaidAmount += amount;
    }
}
