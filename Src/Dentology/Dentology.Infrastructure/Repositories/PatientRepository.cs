using Dentology.Domain.Patients;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class PatientRepository(DentologyDbContext context) : BaseRepository<Patient>(context), IPatientRepository
{
    /// <summary>Digits needed before a number search starts matching (avoids "1" listing everyone).</summary>
    public const int MinimumDigitsForNumberSearch = 3;

    public Task<Patient?> GetWithInsuranceAsync(Guid id, CancellationToken cancellationToken = default)
        => WithInsurance().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<Patient> Items, int Total)> SearchAsync(
        PatientSearch search,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = Filter(Set.AsQueryable(), search);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await Filter(WithInsurance(), search)
            .OrderBy(p => p.SearchName)
            .ThenBy(p => p.RecordNumber)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (items, total);
    }

    public Task<Patient?> FindByNationalIdAsync(string nationalId, Guid? exceptPatientId = null, CancellationToken cancellationToken = default)
        => Set.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .FirstOrDefaultAsync(p => p.NationalId == nationalId && p.Id != exceptPatientId, cancellationToken);

    public async Task<IReadOnlyList<PatientKey>> GetKeysAsync(CancellationToken cancellationToken = default)
        => await Set.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .AsNoTracking()
            .Select(p => new PatientKey(p.RecordNumber, p.NationalId, p.SearchName, p.Phone))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Patient>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await Set.Where(p => ids.Contains(p.Id)).AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> NextRecordNumberAsync(CancellationToken cancellationToken = default)
    {
        var last = await Set.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .MaxAsync(p => (int?)p.RecordNumber, cancellationToken)
            .ConfigureAwait(false);
        return (last ?? 0) + 1;
    }

    private IQueryable<Patient> WithInsurance()
        => Set.Include(p => p.Insurances).ThenInclude(i => i.InsuranceProvider);

    private IQueryable<Patient> Filter(IQueryable<Patient> query, PatientSearch search)
    {
        var alerts = Context.MedicalAlerts;
        if (!string.IsNullOrWhiteSpace(search.Text))
        {
            var text = search.Text.Trim();
            if (text.Any(char.IsLetter))
            {
                // Every word must appear in the name, in any order: "vargas camila" finds Camila Vargas.
                foreach (var word in SearchText.Normalize(text).Split(' '))
                {
                    query = query.Where(p => p.SearchName.Contains(word));
                }
            }
            else
            {
                var digits = new string([.. text.Where(char.IsDigit)]);
                query = digits.Length >= MinimumDigitsForNumberSearch
                    ? query.Where(p => p.NationalId!.Contains(digits) || p.Phone!.Contains(digits))
                    : query.Where(_ => false);
            }
        }

        if (search.WithMedicalAlerts)
        {
            query = query.Where(p => alerts.Any(a => a.PatientId == p.Id && a.DeactivatedAt == null));
        }

        if (search.InsuranceProviderId is { } providerId)
        {
            query = query.Where(p => p.Insurances.Any(i => i.EndedAt == null && i.InsuranceProviderId == providerId));
        }
        else if (search.WithoutInsurance)
        {
            query = query.Where(p => !p.Insurances.Any(i => i.EndedAt == null));
        }

        return query;
    }
}
