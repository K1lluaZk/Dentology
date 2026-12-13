using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;

namespace Dentology.Application.Billing;

internal static class BillingMappings
{
    public static ChargeDto ToDto(this Charge charge, BranchClock clock, IReadOnlyDictionary<Guid, Invoice>? invoices = null) => new(
        charge.Id,
        charge.AppointmentId,
        Appointment.FormatNumber(charge.AppointmentNumber),
        charge.Code,
        charge.Name,
        charge.Tooth,
        ToothSurfaceCodes.FormatOrNull(charge.Surfaces),
        charge.Quantity,
        charge.Amount,
        charge.PaidAmount,
        charge.Balance,
        clock.ToLocal(charge.ChargedAt))
    {
        InvoiceId = charge.InvoiceId,
        InvoiceNcf = charge.InvoiceId is { } invoiceId && invoices?.GetValueOrDefault(invoiceId) is { } invoice ? invoice.Ncf : null,
    };

    public static PaymentDto ToDto(
        this Payment payment,
        Patient patient,
        IReadOnlyDictionary<Guid, Charge> charges,
        BranchClock clock,
        IReadOnlyDictionary<Guid, string> names,
        Invoice? invoice = null) => new(
        payment.Id,
        Payment.FormatNumber(payment.Number),
        payment.PatientId,
        patient.FullName,
        Patient.FormatRecordNumber(patient.RecordNumber),
        payment.Amount,
        payment.Method.ToString(),
        payment.Reference,
        payment.Note,
        clock.ToLocal(payment.PaidAt),
        Guid.TryParse(payment.CreatedBy, out var cashier) ? names.GetValueOrDefault(cashier) : null,
        payment.CashSessionId,
        payment.BalanceAfter,
        [.. payment.Allocations.Select(a => charges.TryGetValue(a.ChargeId, out var charge)
            ? new PaymentAllocationDto(a.ChargeId, charge.Code, charge.Name, charge.Tooth, ToothSurfaceCodes.FormatOrNull(charge.Surfaces), a.Amount)
            : new PaymentAllocationDto(a.ChargeId, string.Empty, string.Empty, null, null, a.Amount))])
        {
            Status = payment.Status.ToString(),
            VoidedAt = payment.VoidedAt is { } voidedAt ? clock.ToLocal(voidedAt) : null,
            VoidedBy = payment.VoidedBy is { } voidedBy ? names.GetValueOrDefault(voidedBy) : null,
            VoidReason = payment.VoidReason,
            InvoiceId = invoice?.Id,
            InvoiceNcf = invoice?.Ncf,
        };

    public static InvoiceDto ToDto(this Invoice invoice, Patient patient, BranchClock clock, IReadOnlyDictionary<Guid, string> names) => new(
        invoice.Id,
        invoice.Ncf,
        invoice.Type.ToString(),
        invoice.PatientId,
        patient.FullName,
        Patient.FormatRecordNumber(patient.RecordNumber),
        invoice.CustomerName,
        invoice.CustomerTaxId,
        clock.ToLocal(invoice.IssuedAt),
        names.GetValueOrDefault(invoice.IssuedBy),
        invoice.NcfExpiresOn,
        invoice.CashSessionId,
        invoice.PaymentId,
        [.. invoice.Lines.Select(l => new InvoiceLineDto(l.ChargeId, l.Code, l.Name, l.Tooth, ToothSurfaceCodes.FormatOrNull(l.Surfaces), l.Quantity, l.UnitPrice, l.Amount))],
        invoice.Total,
        invoice.Status.ToString(),
        invoice.VoidedAt is { } voidedAt ? clock.ToLocal(voidedAt) : null,
        invoice.VoidedBy is { } voidedBy ? names.GetValueOrDefault(voidedBy) : null,
        invoice.VoidReason);

    /// <summary>Users an invoice's DTO names.</summary>
    public static IEnumerable<Guid> UserIds(this Invoice invoice)
    {
        yield return invoice.IssuedBy;
        if (invoice.VoidedBy is { } voidedBy)
        {
            yield return voidedBy;
        }
    }

    public static CashSessionDto ToDto(
        this CashSession session,
        Branch branch,
        IReadOnlyList<Payment> all,
        IReadOnlyList<Invoice> invoices,
        IReadOnlyDictionary<Guid, string> names,
        bool canClose)
    {
        var clock = BranchClock.For(branch);
        var payments = all.Where(p => !p.IsVoided).ToList();
        var voided = all.Where(p => p.IsVoided).ToList();
        var valid = invoices.Where(i => !i.IsVoided).ToList();
        var byMethod = Enum.GetValues<PaymentMethod>()
            .Select(method =>
            {
                var ofMethod = payments.Where(p => p.Method == method).ToList();
                return new MethodTotalDto(method.ToString(), ofMethod.Count, ofMethod.Sum(p => p.Amount));
            })
            .ToList();
        return new CashSessionDto(
            session.Id,
            session.BranchId,
            branch.Name,
            session.Status.ToString(),
            clock.ToLocal(session.OpenedAt),
            names.GetValueOrDefault(session.OpenedBy),
            session.OpeningFloat,
            payments.Count,
            payments.Sum(p => p.Amount),
            byMethod,
            payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount),
            session.ExpectedCash ?? session.ExpectedCashFrom(payments),
            session.ClosedAt is { } closedAt ? clock.ToLocal(closedAt) : null,
            session.ClosedBy is { } closedBy ? names.GetValueOrDefault(closedBy) : null,
            session.CountedCash,
            session.Difference,
            session.Notes)
        {
            OpenedById = session.OpenedBy,
            VoidedCount = voided.Count,
            VoidedTotal = voided.Sum(p => p.Amount),
            InvoiceCount = valid.Count,
            InvoiceTotal = valid.Sum(i => i.Total),
            CanClose = canClose && session.IsOpen,
        };
    }

    /// <summary>User ids a session's DTO shows by name.</summary>
    public static IEnumerable<Guid> UserIds(this CashSession session)
    {
        yield return session.OpenedBy;
        if (session.ClosedBy is { } closedBy)
        {
            yield return closedBy;
        }
    }

    /// <summary>Users the payments' DTOs name: their cashiers (creators) and who voided them.</summary>
    public static IEnumerable<Guid> CashierIds(this IEnumerable<Payment> payments)
        => payments
            .SelectMany(p => new[] { Guid.TryParse(p.CreatedBy, out var id) ? id : Guid.Empty, p.VoidedBy ?? Guid.Empty })
            .Where(id => id != Guid.Empty);
}
