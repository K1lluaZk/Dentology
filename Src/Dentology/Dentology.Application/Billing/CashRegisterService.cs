using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Billing;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Pdf;

namespace Dentology.Application.Billing;

public interface ICashRegisterService
{
    /// <summary>
    /// The current user's open shift at the branch, their last closed one and the other cashiers' open shifts.
    /// No branch given: the user's own, else the first.
    /// </summary>
    Task<CashRegisterDto> GetAsync(Guid? branchId, CancellationToken cancellationToken = default);

    /// <summary>The branch's shifts opened on that local day, oldest first.</summary>
    Task<IReadOnlyList<CashSessionDto>> GetDayAsync(Guid branchId, DateOnly date, CancellationToken cancellationToken = default);

    Task<CashSessionDto> GetSessionAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CashSessionDto> OpenAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the shift (its cashier or an admin; 403 <c>not_your_cash_session</c> otherwise): counted vs expected
    /// cash; a difference needs a note. No payments or voids after that.
    /// </summary>
    Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary>The shift's payments, voided ones included, oldest first.</summary>
    Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Invoices issued in the shift, oldest first.</summary>
    Task<IReadOnlyList<InvoiceDto>> GetInvoicesAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The shift report (PDF): totals by method, cash count, payments, voids and invoices.</summary>
    Task<(byte[] Pdf, string FileName)> GetReportAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Cash register shifts, one per cashier and branch (formal cash closing, Sprints 14–15).</summary>
public sealed class CashRegisterService(
    IBillingRepository billing,
    IFiscalRepository fiscal,
    IClinicRepository clinics,
    ICashClosingRenderer renderer,
    IRepository<Branch> branches,
    IPatientRepository patients,
    IUserRepository users,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    ICurrentUserContext currentUser,
    TimeProvider timeProvider) : ICashRegisterService
{
    public async Task<CashRegisterDto> GetAsync(Guid? branchId, CancellationToken cancellationToken = default)
    {
        var all = (await branches.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .OrderBy(b => b.Name, StringComparer.CurrentCulture)
            .ToList();
        var branch = await PickBranchAsync(all, branchId, cancellationToken).ConfigureAwait(false);
        var me = await MeAsync(cancellationToken).ConfigureAwait(false);
        var open = await billing.GetOpenSessionAsync(branch.Id, me.Id, cancellationToken).ConfigureAwait(false);
        var last = await billing.GetLastClosedSessionAsync(branch.Id, me.Id, cancellationToken).ConfigureAwait(false);
        var others = new List<CashSessionDto>();
        foreach (var other in (await billing.GetOpenSessionsAsync(branch.Id, cancellationToken).ConfigureAwait(false)).Where(s => s.OpenedBy != me.Id))
        {
            others.Add(await ToDtoAsync(other, branch, me, cancellationToken).ConfigureAwait(false));
        }

        return new CashRegisterDto(
            branch.Id,
            [.. all.Select(b => new BranchOptionDto(b.Id, b.Name))],
            BranchClock.For(branch).ToLocal(timeProvider.GetUtcNow().UtcDateTime),
            open is null ? null : await ToDtoAsync(open, branch, me, cancellationToken).ConfigureAwait(false),
            last is null ? null : await ToDtoAsync(last, branch, me, cancellationToken).ConfigureAwait(false))
        {
            OtherOpen = others,
        };
    }

    public async Task<IReadOnlyList<CashSessionDto>> GetDayAsync(Guid branchId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var branch = await branches.GetByIdAsync(branchId, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(Branch), branchId);
        var me = await MeAsync(cancellationToken).ConfigureAwait(false);
        var (from, to) = BranchClock.For(branch).DayInUtc(date);
        var result = new List<CashSessionDto>();
        foreach (var session in await billing.GetSessionsAsync(branch.Id, from, to, cancellationToken).ConfigureAwait(false))
        {
            result.Add(await ToDtoAsync(session, branch, me, cancellationToken).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<CashSessionDto> GetSessionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(session, branch, await MeAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CashSessionDto> OpenAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        if (!Money.IsValid(request.OpeningFloat))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidAmount, "The opening float is zero or more, with at most two decimals.");
        }

        var me = await MeAsync(cancellationToken).ConfigureAwait(false);
        if (await billing.GetOpenSessionAsync(branch.Id, me.Id, cancellationToken).ConfigureAwait(false) is not null)
        {
            throw new ConflictException(BillingErrorCodes.CashSessionAlreadyOpen, "You already have an open cash shift at the branch.");
        }

        var session = CashSession.Open(branch.Id, me.Id, request.OpeningFloat, timeProvider.GetUtcNow().UtcDateTime);
        await billing.AddSessionAsync(session, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(session, branch, me, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        if (!session.IsOpen)
        {
            throw new ConflictException(BillingErrorCodes.CashSessionClosed, "The cash session is already closed.");
        }

        var me = await MeAsync(cancellationToken).ConfigureAwait(false);
        if (!MayClose(session, me))
        {
            throw new ForbiddenException(FiscalErrorCodes.NotYourCashSession, "A shift is closed by its cashier or an admin.");
        }

        if (!Money.IsValid(request.CountedCash))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidAmount, "Counted cash is zero or more, with at most two decimals.");
        }

        var payments = (await billing.GetPaymentsBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false)).Where(p => !p.IsVoided).ToList();
        if (request.CountedCash != session.ExpectedCashFrom(payments) && string.IsNullOrWhiteSpace(request.Notes))
        {
            throw new BusinessRuleException(BillingErrorCodes.ClosingNoteRequired, "Explain the difference between counted and expected cash.");
        }

        session.Close(payments, request.CountedCash, request.Notes, me.Id, timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(session, branch, me, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        var payments = await billing.GetPaymentsBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        var people = (await patients.GetManyAsync([.. payments.Select(p => p.PatientId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var charges = (await billing.GetChargesAsync(payments.SelectMany(p => p.Allocations).Select(a => a.ChargeId), cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id);
        var names = await users.GetNamesAsync(payments.CashierIds().Distinct(), cancellationToken).ConfigureAwait(false);
        var invoices = (await fiscal.GetInvoicesByPaymentsAsync(payments.Select(p => p.Id), cancellationToken).ConfigureAwait(false))
            .GroupBy(i => i.PaymentId!.Value)
            .ToDictionary(g => g.Key, g => g.MaxBy(i => i.IssuedAt)!);
        var clock = BranchClock.For(branch);
        return [.. payments.Where(p => people.ContainsKey(p.PatientId)).Select(p => p.ToDto(people[p.PatientId], charges, clock, names, invoices.GetValueOrDefault(p.Id)))];
    }

    public async Task<IReadOnlyList<InvoiceDto>> GetInvoicesAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        var invoices = await fiscal.GetInvoicesBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        var people = (await patients.GetManyAsync([.. invoices.Select(i => i.PatientId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var names = await users.GetNamesAsync(invoices.SelectMany(i => i.UserIds()).Distinct(), cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        return [.. invoices.Where(i => people.ContainsKey(i.PatientId)).Select(i => i.ToDto(people[i.PatientId], clock, names))];
    }

    public async Task<(byte[] Pdf, string FileName)> GetReportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dto = await GetSessionAsync(id, cancellationToken).ConfigureAwait(false);
        var payments = await GetPaymentsAsync(id, cancellationToken).ConfigureAwait(false);
        var invoices = await GetInvoicesAsync(id, cancellationToken).ConfigureAwait(false);
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        var clinic = await clinics.GetByIdAsync(session.ClinicId, cancellationToken).ConfigureAwait(false);
        var pdf = renderer.Render(new CashClosingModel(
            clinic?.Name ?? string.Empty,
            dto.BranchName,
            dto.OpenedBy,
            dto.OpenedAt,
            dto.ClosedAt,
            dto.ClosedBy,
            dto.OpeningFloat,
            [.. dto.ByMethod.Select(m => new CashClosingMethod(m.Method, m.Count, m.Amount))],
            dto.Total,
            dto.CashPayments,
            dto.ExpectedCash,
            dto.CountedCash,
            dto.Difference,
            dto.Notes,
            [.. payments.Select(p => new CashClosingPayment(p.Number, p.PaidAt, p.PatientName, p.Method, p.Amount, p.VoidReason))],
            [.. invoices.Select(i => new CashClosingInvoice(i.Ncf, i.IssuedAt, i.CustomerName, i.Total, i.Status == nameof(InvoiceStatus.Voided)))],
            BranchClock.For(branch).ToLocal(timeProvider.GetUtcNow().UtcDateTime)));
        return (pdf, $"cierre-caja-{dto.OpenedAt:yyyy-MM-dd-HHmm}.pdf");
    }

    private static bool MayClose(CashSession session, User me) => session.OpenedBy == me.Id || me.Role == UserRole.Admin;

    private async Task<User> MeAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.RequireUserId();
        return await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(User), id);
    }

    private async Task<CashSession> SessionAsync(Guid id, CancellationToken cancellationToken)
        => await billing.GetSessionAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(CashSession), id);

    private async Task<CashSessionDto> ToDtoAsync(CashSession session, Branch branch, User me, CancellationToken cancellationToken)
    {
        var payments = await billing.GetPaymentsBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        var invoices = await fiscal.GetInvoicesBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(session.UserIds().Distinct(), cancellationToken).ConfigureAwait(false);
        return session.ToDto(branch, payments, invoices, names, MayClose(session, me));
    }

    private async Task<Branch> PickBranchAsync(List<Branch> all, Guid? branchId, CancellationToken cancellationToken)
    {
        if (branchId is { } id)
        {
            return all.FirstOrDefault(b => b.Id == id) ?? throw new NotFoundException(nameof(Branch), id);
        }

        var me = await users.GetByIdAsync(currentUser.RequireUserId(), cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(b => b.Id == me?.BranchId)
            ?? (all.Count > 0 ? all[0] : null)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidBranch, "The clinic has no branch yet.");
    }
}
