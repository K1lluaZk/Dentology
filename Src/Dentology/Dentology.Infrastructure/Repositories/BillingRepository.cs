using Dentology.Domain.Billing;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>
/// Charges, payments and cash sessions of the current clinic (tenant filter). Never saves.
/// SQLite stores decimals as text, so money is summed in memory, never in SQL.
/// </summary>
public sealed class BillingRepository(DentologyDbContext context) : IBillingRepository
{
    public Task AddChargesAsync(IEnumerable<Charge> charges, CancellationToken cancellationToken = default)
        => context.Charges.AddRangeAsync(charges, cancellationToken);

    public async Task<IReadOnlyList<Charge>> GetChargesAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Ordered(await context.Charges.Where(c => c.PatientId == patientId).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<IReadOnlyList<Charge>> GetChargesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.Distinct().ToList();
        return Ordered(await context.Charges.Where(c => wanted.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<Charge>> GetUnpaidChargesAsync(CancellationToken cancellationToken = default)
    {
        // Compares as numbers on SQLite (decimals are stored as text); covered by the billing integration tests.
        var unpaid = await context.Charges.Where(c => c.PaidAmount < c.Amount).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Ordered(unpaid);
    }

    public async Task<int> NextPaymentNumberAsync(CancellationToken cancellationToken = default)
        => (await context.Payments.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter]).MaxAsync(p => (int?)p.Number, cancellationToken).ConfigureAwait(false) ?? 0) + 1;

    public async Task AddPaymentAsync(Payment payment, CancellationToken cancellationToken = default)
        => await context.Payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);

    public Task<Payment?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default)
        => context.Payments.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetPaymentsByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.Payments
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Payment>> GetPaymentsBySessionAsync(Guid cashSessionId, CancellationToken cancellationToken = default)
        => await context.Payments
            .Where(p => p.CashSessionId == cashSessionId)
            .OrderBy(p => p.PaidAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<CashSession?> GetOpenSessionAsync(Guid branchId, Guid cashierId, CancellationToken cancellationToken = default)
        => context.CashSessions.FirstOrDefaultAsync(s => s.BranchId == branchId && s.OpenedBy == cashierId && s.Status == CashSessionStatus.Open, cancellationToken);

    public async Task<IReadOnlyList<CashSession>> GetOpenSessionsAsync(Guid branchId, CancellationToken cancellationToken = default)
        => await context.CashSessions
            .Where(s => s.BranchId == branchId && s.Status == CashSessionStatus.Open)
            .OrderBy(s => s.OpenedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CashSession>> GetSessionsAsync(Guid branchId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        => await context.CashSessions
            .Where(s => s.BranchId == branchId && s.OpenedAt >= fromUtc && s.OpenedAt < toUtc)
            .OrderBy(s => s.OpenedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<CashSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken = default)
        => context.CashSessions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<CashSession?> GetLastClosedSessionAsync(Guid branchId, Guid cashierId, CancellationToken cancellationToken = default)
        => context.CashSessions
            .Where(s => s.BranchId == branchId && s.OpenedBy == cashierId && s.Status == CashSessionStatus.Closed)
            .OrderByDescending(s => s.ClosedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddSessionAsync(CashSession session, CancellationToken cancellationToken = default)
        => await context.CashSessions.AddAsync(session, cancellationToken).ConfigureAwait(false);

    private static List<Charge> Ordered(IEnumerable<Charge> charges)
        => [.. charges.OrderBy(c => c.ChargedAt).ThenBy(c => c.Code, StringComparer.Ordinal).ThenBy(c => c.Id)];
}
