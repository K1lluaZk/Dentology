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

namespace Dentology.Application.Billing;

public interface ICashRegisterService
{
    /// <summary>The branch's open shift and its last closed one. No branch given: the user's own, else the first.</summary>
    Task<CashRegisterDto> GetAsync(Guid? branchId, CancellationToken cancellationToken = default);

    Task<CashSessionDto> OpenAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Closes the shift: counted vs expected cash; a difference needs a note. No payments after that.</summary>
    Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary>The shift's payments, oldest first.</summary>
    Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Cash register shifts per branch (simple daily closing, Sprint 7).</summary>
public sealed class CashRegisterService(
    IBillingRepository billing,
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
        var open = await billing.GetOpenSessionAsync(branch.Id, cancellationToken).ConfigureAwait(false);
        var last = await billing.GetLastClosedSessionAsync(branch.Id, cancellationToken).ConfigureAwait(false);
        return new CashRegisterDto(
            branch.Id,
            [.. all.Select(b => new BranchOptionDto(b.Id, b.Name))],
            BranchClock.For(branch).ToLocal(timeProvider.GetUtcNow().UtcDateTime),
            open is null ? null : await ToDtoAsync(open, branch, cancellationToken).ConfigureAwait(false),
            last is null ? null : await ToDtoAsync(last, branch, cancellationToken).ConfigureAwait(false));
    }

    public async Task<CashSessionDto> OpenAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        if (!Money.IsValid(request.OpeningFloat))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidAmount, "The opening float is zero or more, with at most two decimals.");
        }

        if (await billing.GetOpenSessionAsync(branch.Id, cancellationToken).ConfigureAwait(false) is not null)
        {
            throw new ConflictException(BillingErrorCodes.CashSessionAlreadyOpen, "The branch already has an open cash session.");
        }

        var session = CashSession.Open(branch.Id, currentUser.RequireUserId(), request.OpeningFloat, timeProvider.GetUtcNow().UtcDateTime);
        await billing.AddSessionAsync(session, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(session, branch, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CashSessionDto> CloseAsync(Guid id, CloseCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var session = await SessionAsync(id, cancellationToken).ConfigureAwait(false);
        if (!session.IsOpen)
        {
            throw new ConflictException(BillingErrorCodes.CashSessionClosed, "The cash session is already closed.");
        }

        if (!Money.IsValid(request.CountedCash))
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidAmount, "Counted cash is zero or more, with at most two decimals.");
        }

        var payments = await billing.GetPaymentsBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        if (request.CountedCash != session.ExpectedCashFrom(payments) && string.IsNullOrWhiteSpace(request.Notes))
        {
            throw new BusinessRuleException(BillingErrorCodes.ClosingNoteRequired, "Explain the difference between counted and expected cash.");
        }

        session.Close([.. payments], request.CountedCash, request.Notes, currentUser.RequireUserId(), timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(session.BranchId, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(session, branch, cancellationToken).ConfigureAwait(false);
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
        var clock = BranchClock.For(branch);
        return [.. payments.Where(p => people.ContainsKey(p.PatientId)).Select(p => p.ToDto(people[p.PatientId], charges, clock, names))];
    }

    private async Task<CashSession> SessionAsync(Guid id, CancellationToken cancellationToken)
        => await billing.GetSessionAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(CashSession), id);

    private async Task<CashSessionDto> ToDtoAsync(CashSession session, Branch branch, CancellationToken cancellationToken)
    {
        var payments = await billing.GetPaymentsBySessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(session.UserIds().Distinct(), cancellationToken).ConfigureAwait(false);
        return session.ToDto(branch, payments, names);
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
