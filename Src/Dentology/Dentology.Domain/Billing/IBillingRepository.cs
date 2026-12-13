namespace Dentology.Domain.Billing;

/// <summary>Charges, payments and cash sessions of the current clinic. Never saves: the unit of work commits.</summary>
public interface IBillingRepository
{
    Task AddChargesAsync(IEnumerable<Charge> charges, CancellationToken cancellationToken = default);

    /// <summary>Every charge of the patient, oldest first.</summary>
    Task<IReadOnlyList<Charge>> GetChargesAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Charge>> GetChargesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Charges with a balance, across patients (the billing queue).</summary>
    Task<IReadOnlyList<Charge>> GetUnpaidChargesAsync(CancellationToken cancellationToken = default);

    Task<int> NextPaymentNumberAsync(CancellationToken cancellationToken = default);

    Task AddPaymentAsync(Payment payment, CancellationToken cancellationToken = default);

    Task<Payment?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The patient's payments, newest first.</summary>
    Task<IReadOnlyList<Payment>> GetPaymentsByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>The session's payments, oldest first.</summary>
    Task<IReadOnlyList<Payment>> GetPaymentsBySessionAsync(Guid cashSessionId, CancellationToken cancellationToken = default);

    /// <summary>The cashier's open shift at the branch, if any.</summary>
    Task<CashSession?> GetOpenSessionAsync(Guid branchId, Guid cashierId, CancellationToken cancellationToken = default);

    /// <summary>Every open shift at the branch, oldest first.</summary>
    Task<IReadOnlyList<CashSession>> GetOpenSessionsAsync(Guid branchId, CancellationToken cancellationToken = default);

    /// <summary>The branch's shifts opened in [fromUtc, toUtc), oldest first.</summary>
    Task<IReadOnlyList<CashSession>> GetSessionsAsync(Guid branchId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    Task<CashSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The cashier's latest closed shift at the branch, if any.</summary>
    Task<CashSession?> GetLastClosedSessionAsync(Guid branchId, Guid cashierId, CancellationToken cancellationToken = default);

    Task AddSessionAsync(CashSession session, CancellationToken cancellationToken = default);
}
