using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Domain.Billing;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Pdf;

namespace Dentology.Application.Billing;

public interface IBillingService
{
    /// <summary>Patients who owe something, biggest balance first (the billing queue).</summary>
    Task<IReadOnlyList<PendingAccountDto>> GetPendingAccountsAsync(CancellationToken cancellationToken = default);

    Task<PatientAccountDto> GetAccountAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a full or partial payment into the current user's open shift at the branch. Every appointment whose
    /// charges it touches moves from PendingPayment to Completed (a partial payment counts; the rest stays as
    /// balance). With invoice options it also issues an invoice (NCF) for the chosen charges, in the same commit.
    /// </summary>
    Task<PaymentDto> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Voids a payment (Admin, with a reason) while its shift is open: its charges get their balance back and the
    /// shift stops counting it. Appointments it completed stay completed; an invoice issued with it stays valid.
    /// </summary>
    Task<PaymentDto> VoidPaymentAsync(Guid id, VoidRequest request, CancellationToken cancellationToken = default);

    Task<PaymentDto> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The payment's receipt as a PDF.</summary>
    Task<(byte[] Pdf, string FileName)> GetReceiptAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Basic billing (work plan §9.2–9.3, Sprint 7): charges from closed notes, payments and balances.</summary>
public sealed class BillingService(
    IBillingRepository billing,
    IFiscalRepository fiscal,
    IInvoiceIssuer invoiceIssuer,
    IPatientRepository patients,
    IRepository<Branch> branches,
    IClinicRepository clinics,
    IUserRepository users,
    ISchedulingRepository scheduling,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    IScheduleNotifier notifier,
    ICurrentUserContext currentUser,
    IReceiptRenderer receipts,
    TimeProvider timeProvider) : IBillingService
{
    public async Task<IReadOnlyList<PendingAccountDto>> GetPendingAccountsAsync(CancellationToken cancellationToken = default)
    {
        var unpaid = await billing.GetUnpaidChargesAsync(cancellationToken).ConfigureAwait(false);
        var byPatient = unpaid.GroupBy(c => c.PatientId).ToList();
        var people = (await patients.GetManyAsync([.. byPatient.Select(g => g.Key)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var clocks = await ClocksAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. byPatient
                .Where(g => people.ContainsKey(g.Key))
                .Select(g =>
                {
                    var patient = people[g.Key];
                    var oldest = g.MinBy(c => c.ChargedAt)!;
                    return new PendingAccountDto(
                        patient.Id,
                        patient.FullName,
                        Patient.FormatRecordNumber(patient.RecordNumber),
                        patient.Phone,
                        g.Sum(c => c.Balance),
                        g.Count(),
                        clocks.For(oldest.BranchId).ToLocal(oldest.ChargedAt));
                })
                .OrderByDescending(a => a.Balance)
                .ThenBy(a => a.OldestChargeAt),
        ];
    }

    public async Task<PatientAccountDto> GetAccountAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        var patient = await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var charges = await billing.GetChargesAsync(patientId, cancellationToken).ConfigureAwait(false);
        var payments = await billing.GetPaymentsByPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var invoices = await fiscal.GetInvoicesByPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var clocks = await ClocksAsync(cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(payments.CashierIds().Concat(invoices.SelectMany(i => i.UserIds())).Distinct(), cancellationToken).ConfigureAwait(false);
        var byId = charges.ToDictionary(c => c.Id);
        var invoiceById = invoices.ToDictionary(i => i.Id);
        var invoiceByPayment = invoices.Where(i => i.PaymentId is not null).GroupBy(i => i.PaymentId!.Value).ToDictionary(g => g.Key, g => g.MaxBy(i => i.IssuedAt)!);
        return new PatientAccountDto(
            patient.Id,
            patient.FullName,
            Patient.FormatRecordNumber(patient.RecordNumber),
            charges.Sum(c => c.Balance),
            [.. charges.Select(c => c.ToDto(clocks.For(c.BranchId), invoiceById))],
            [.. payments.Select(p => p.ToDto(patient, byId, clocks.For(p.BranchId), names, invoiceByPayment.GetValueOrDefault(p.Id)))])
        {
            Invoices = [.. invoices.Select(i => i.ToDto(patient, clocks.For(i.BranchId), names))],
        };
    }

    public async Task<PaymentDto> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await PatientAsync(request.PatientId, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        var session = await billing.GetOpenSessionAsync(branch.Id, currentUser.RequireUserId(), cancellationToken).ConfigureAwait(false)
            ?? throw new ConflictException(BillingErrorCodes.NoOpenCashSession, "Open your cash shift at the branch before recording payments.");
        if (!Enum.TryParse<PaymentMethod>(request.Method, ignoreCase: false, out var method) || !Enum.IsDefined(method))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidPaymentMethod, $"Use one of: {string.Join(", ", PaymentMethods.All)}.");
        }

        if (!Money.IsPositive(request.Amount))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidAmount, "The amount is more than zero, with at most two decimals.");
        }

        var reference = method == PaymentMethod.Cash || string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim();
        if (method != PaymentMethod.Cash && reference is null)
        {
            throw new BusinessRuleException(BillingErrorCodes.ReferenceRequired, "Card and transfer payments need the approval number or reference.");
        }

        var unpaid = (await billing.GetChargesAsync(patient.Id, cancellationToken).ConfigureAwait(false)).Where(c => !c.IsPaid).ToList();
        var chosen = request.ChargeIds.Distinct().ToList();
        if (chosen.Count == 0 || chosen.Any(id => unpaid.All(c => c.Id != id)))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidCharges, "Pick one or more of the patient's unpaid charges.");
        }

        if (request.Amount > unpaid.Where(c => chosen.Contains(c.Id)).Sum(c => c.Balance))
        {
            throw new BusinessRuleException(BillingErrorCodes.AmountExceedsBalance, "The amount is more than the chosen charges' balance.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var number = await billing.NextPaymentNumberAsync(cancellationToken).ConfigureAwait(false);
        var payment = Payment.Record(session, number, unpaid, chosen, request.Amount, method, reference, request.Note, now);
        await billing.AddPaymentAsync(payment, cancellationToken).ConfigureAwait(false);
        var invoice = request.Invoice is { } options
            ? await invoiceIssuer.IssueAsync(patient, branch, [.. unpaid.Where(c => chosen.Contains(c.Id))], options, session.Id, payment.Id, now, cancellationToken).ConfigureAwait(false)
            : null;

        var completed = new List<Appointment>();
        var paidAppointments = unpaid.Where(c => payment.Allocations.Any(a => a.ChargeId == c.Id)).Select(c => c.AppointmentId).Distinct();
        foreach (var appointmentId in paidAppointments)
        {
            var appointment = await lookup.AppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
            if (appointment.Status == AppointmentStatus.PendingPayment)
            {
                await scheduling.AddStatusHistoryAsync(appointment.Complete(now), cancellationToken).ConfigureAwait(false);
                completed.Add(appointment);
            }
        }

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);

        var clocks = await ClocksAsync(cancellationToken).ConfigureAwait(false);
        foreach (var appointment in completed)
        {
            var day = DateOnly.FromDateTime(clocks.For(appointment.BranchId).ToLocal(appointment.StartsAt));
            await notifier.BranchChangedAsync(appointment.BranchId, day, appointment.Id, cancellationToken).ConfigureAwait(false);
        }

        var names = await users.GetNamesAsync([currentUser.RequireUserId()], cancellationToken).ConfigureAwait(false);
        return payment.ToDto(patient, unpaid.ToDictionary(c => c.Id), clocks.For(payment.BranchId), names, invoice);
    }

    public async Task<PaymentDto> VoidPaymentAsync(Guid id, VoidRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (payment, patient, charges) = await LoadPaymentAsync(id, cancellationToken).ConfigureAwait(false);
        if (payment.IsVoided)
        {
            throw new ConflictException(FiscalErrorCodes.AlreadyVoided, "The payment is already voided.");
        }

        var reason = FiscalService.VoidReason(request, Payment.MaxVoidReasonLength);
        var session = await billing.GetSessionAsync(payment.CashSessionId, cancellationToken).ConfigureAwait(false);
        if (session is not { IsOpen: true })
        {
            throw new ConflictException(BillingErrorCodes.CashSessionClosed, "A payment is voided only while its cash shift is open.");
        }

        payment.Void(reason, session, [.. charges.Values], currentUser.RequireUserId(), timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await GetPaymentAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentDto> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var (payment, patient, charges) = await LoadPaymentAsync(id, cancellationToken).ConfigureAwait(false);
        var clocks = await ClocksAsync(cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(new[] { payment }.CashierIds(), cancellationToken).ConfigureAwait(false);
        var invoice = (await fiscal.GetInvoicesByPaymentsAsync([payment.Id], cancellationToken).ConfigureAwait(false)).MaxBy(i => i.IssuedAt);
        return payment.ToDto(patient, charges, clocks.For(payment.BranchId), names, invoice);
    }

    public async Task<(byte[] Pdf, string FileName)> GetReceiptAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var (payment, patient, charges) = await LoadPaymentAsync(id, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(payment.BranchId, cancellationToken).ConfigureAwait(false);
        var clinic = await clinics.GetByIdAsync(payment.ClinicId, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(new[] { payment }.CashierIds(), cancellationToken).ConfigureAwait(false);
        var invoice = (await fiscal.GetInvoicesByPaymentsAsync([payment.Id], cancellationToken).ConfigureAwait(false)).MaxBy(i => i.IssuedAt);
        var dto = payment.ToDto(patient, charges, BranchClock.For(branch), names, invoice);
        var pdf = receipts.Render(new ReceiptModel(
            clinic?.Name ?? string.Empty,
            clinic?.TaxId,
            branch.Name,
            branch.Address,
            branch.Phone,
            dto.Number,
            dto.PaidAt,
            dto.PatientName,
            dto.PatientRecordNumber,
            [.. dto.Allocations.Select(a => new ReceiptLine(a.Code, a.Name, a.Tooth, a.Surfaces, a.Amount))],
            dto.Amount,
            dto.Method,
            dto.Reference,
            dto.Note,
            dto.ReceivedBy,
            dto.BalanceAfter)
        {
            VoidReason = dto.VoidReason,
            InvoiceNcf = invoice is { IsVoided: false } ? invoice.Ncf : null,
        });
        return (pdf, $"recibo-{dto.Number}.pdf");
    }

    private async Task<Patient> PatientAsync(Guid id, CancellationToken cancellationToken)
        => await patients.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(Patient), id);

    private async Task<(Payment Payment, Patient Patient, IReadOnlyDictionary<Guid, Charge> Charges)> LoadPaymentAsync(Guid id, CancellationToken cancellationToken)
    {
        var payment = await billing.GetPaymentAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(Payment), id);
        var patient = await PatientAsync(payment.PatientId, cancellationToken).ConfigureAwait(false);
        var charges = await billing.GetChargesAsync(payment.Allocations.Select(a => a.ChargeId), cancellationToken).ConfigureAwait(false);
        return (payment, patient, charges.ToDictionary(c => c.Id));
    }

    private async Task<BranchClocks> ClocksAsync(CancellationToken cancellationToken)
        => new(await branches.GetAllAsync(cancellationToken).ConfigureAwait(false));
}

/// <summary>Each branch's clock; an unknown branch reads as the default time zone.</summary>
internal sealed class BranchClocks(IReadOnlyList<Branch> branches)
{
    private static readonly BranchClock Default = BranchClock.For(new Branch("default"));
    private readonly Dictionary<Guid, BranchClock> _clocks = branches.ToDictionary(b => b.Id, BranchClock.For);

    public BranchClock For(Guid branchId) => _clocks.GetValueOrDefault(branchId) ?? Default;
}
