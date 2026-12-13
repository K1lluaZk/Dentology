namespace Dentology.Domain.Billing;

/// <summary>NCF ranges and invoices of the current clinic. Never saves: the unit of work commits.</summary>
public interface IFiscalRepository
{
    /// <summary>Every range, by type and then first number.</summary>
    Task<IReadOnlyList<FiscalSequence>> GetSequencesAsync(CancellationToken cancellationToken = default);

    Task<FiscalSequence?> GetSequenceAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddSequenceAsync(FiscalSequence sequence, CancellationToken cancellationToken = default);

    Task AddInvoiceAsync(Invoice invoice, CancellationToken cancellationToken = default);

    Task<Invoice?> GetInvoiceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Invoice>> GetInvoicesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>The patient's invoices, newest first.</summary>
    Task<IReadOnlyList<Invoice>> GetInvoicesByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>Invoices issued in the shift, oldest first.</summary>
    Task<IReadOnlyList<Invoice>> GetInvoicesBySessionAsync(Guid cashSessionId, CancellationToken cancellationToken = default);

    /// <summary>Invoices issued with these payments.</summary>
    Task<IReadOnlyList<Invoice>> GetInvoicesByPaymentsAsync(IEnumerable<Guid> paymentIds, CancellationToken cancellationToken = default);
}
