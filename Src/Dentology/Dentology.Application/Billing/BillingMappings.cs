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
    public static ChargeDto ToDto(this Charge charge, BranchClock clock) => new(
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
        clock.ToLocal(charge.ChargedAt));

    public static PaymentDto ToDto(
        this Payment payment,
        Patient patient,
        IReadOnlyDictionary<Guid, Charge> charges,
        BranchClock clock,
        IReadOnlyDictionary<Guid, string> names) => new(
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
            : new PaymentAllocationDto(a.ChargeId, string.Empty, string.Empty, null, null, a.Amount))]);

    public static CashSessionDto ToDto(
        this CashSession session,
        Branch branch,
        IReadOnlyList<Payment> payments,
        IReadOnlyDictionary<Guid, string> names)
    {
        var clock = BranchClock.For(branch);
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
            session.Notes);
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

    /// <summary>Cashiers of the payments (their creators).</summary>
    public static IEnumerable<Guid> CashierIds(this IEnumerable<Payment> payments)
        => payments.Select(p => Guid.TryParse(p.CreatedBy, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty);
}
