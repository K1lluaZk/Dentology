using Dentology.Domain.Clinical;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>Procedure catalog and clinical notes of the current clinic (tenant filter). Never saves.</summary>
public sealed class ClinicalRepository(DentologyDbContext context) : IClinicalRepository
{
    public async Task<IReadOnlyList<Procedure>> GetProceduresAsync(bool includeInactive, CancellationToken cancellationToken = default)
        => await context.Procedures
            .Where(p => includeInactive || p.IsActive)
            .OrderBy(p => p.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Procedure?> GetProcedureAsync(Guid id, CancellationToken cancellationToken = default)
        => context.Procedures.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Procedure>> GetProceduresAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.Distinct().ToList();
        return await context.Procedures.Where(p => wanted.Contains(p.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> ProcedureCodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken = default)
        => context.Procedures.AnyAsync(p => p.Code == code && p.Id != exceptId, cancellationToken);

    public async Task AddProcedureAsync(Procedure procedure, CancellationToken cancellationToken = default)
        => await context.Procedures.AddAsync(procedure, cancellationToken).ConfigureAwait(false);

    public Task<ClinicalNote?> GetNoteByAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => context.ClinicalNotes
            .Include(n => n.Addenda.OrderBy(a => a.AddedAt))
            .FirstOrDefaultAsync(n => n.AppointmentId == appointmentId, cancellationToken);

    public async Task<IReadOnlyList<ClinicalNote>> GetNotesByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.ClinicalNotes
            .Include(n => n.Addenda.OrderBy(a => a.AddedAt))
            .Where(n => n.PatientId == patientId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddNoteAsync(ClinicalNote note, CancellationToken cancellationToken = default)
        => await context.ClinicalNotes.AddAsync(note, cancellationToken).ConfigureAwait(false);

    public async Task AddAddendumAsync(ClinicalNoteAddendum addendum, CancellationToken cancellationToken = default)
        => await context.ClinicalNoteAddenda.AddAsync(addendum, cancellationToken).ConfigureAwait(false);
}
