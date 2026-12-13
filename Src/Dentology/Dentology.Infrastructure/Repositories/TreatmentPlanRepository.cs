using Dentology.Domain.Treatment;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>Treatment plans of the current clinic (tenant filter). Never saves.</summary>
public sealed class TreatmentPlanRepository(DentologyDbContext context) : ITreatmentPlanRepository
{
    public Task<TreatmentPlan?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => context.TreatmentPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TreatmentPlan>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.TreatmentPlans
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<int> NextNumberAsync(CancellationToken cancellationToken = default)
        => (await context.TreatmentPlans
            .IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .MaxAsync(p => (int?)p.Number, cancellationToken)
            .ConfigureAwait(false) ?? 0) + 1;

    public async Task AddAsync(TreatmentPlan plan, CancellationToken cancellationToken = default)
        => await context.TreatmentPlans.AddAsync(plan, cancellationToken).ConfigureAwait(false);
}
