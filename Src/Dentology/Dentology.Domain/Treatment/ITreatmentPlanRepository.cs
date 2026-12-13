namespace Dentology.Domain.Treatment;

/// <summary>Treatment plans of the current clinic.</summary>
public interface ITreatmentPlanRepository
{
    Task<TreatmentPlan?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The patient's plans, newest first.</summary>
    Task<IReadOnlyList<TreatmentPlan>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>The next plan number of the clinic (deleted ones count).</summary>
    Task<int> NextNumberAsync(CancellationToken cancellationToken = default);

    Task AddAsync(TreatmentPlan plan, CancellationToken cancellationToken = default);
}
