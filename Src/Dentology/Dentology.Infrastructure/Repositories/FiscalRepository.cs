using Dentology.Domain.Billing;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>NCF ranges and invoices of the current clinic (tenant filter). Never saves.</summary>
public sealed class FiscalRepository(DentologyDbContext context) : IFiscalRepository
{
    public async Task<IReadOnlyList<FiscalSequence>> GetSequencesAsync(CancellationToken cancellationToken = default)
        => [.. (await context.FiscalSequences.ToListAsync(cancellationToken).ConfigureAwait(false)).OrderBy(s => s.Type).ThenBy(s => s.From)];

    public Task<FiscalSequence?> GetSequenceAsync(Guid id, CancellationToken cancellationToken = default)
        => context.FiscalSequences.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task AddSequenceAsync(FiscalSequence sequence, CancellationToken cancellationToken = default)
        => await context.FiscalSequences.AddAsync(sequence, cancellationToken).ConfigureAwait(false);

    public async Task AddInvoiceAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => await context.Invoices.AddAsync(invoice, cancellationToken).ConfigureAwait(false);

    public Task<Invoice?> GetInvoiceAsync(Guid id, CancellationToken cancellationToken = default)
        => context.Invoices.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Invoice>> GetInvoicesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.Distinct().ToList();
        return await context.Invoices.Where(i => wanted.Contains(i.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Invoice>> GetInvoicesByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.Invoices
            .Where(i => i.PatientId == patientId)
            .OrderByDescending(i => i.IssuedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Invoice>> GetInvoicesBySessionAsync(Guid cashSessionId, CancellationToken cancellationToken = default)
        => await context.Invoices
            .Where(i => i.CashSessionId == cashSessionId)
            .OrderBy(i => i.IssuedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Invoice>> GetInvoicesByPaymentsAsync(IEnumerable<Guid> paymentIds, CancellationToken cancellationToken = default)
    {
        var wanted = paymentIds.Distinct().ToList();
        return await context.Invoices
            .Where(i => i.PaymentId != null && wanted.Contains(i.PaymentId.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
