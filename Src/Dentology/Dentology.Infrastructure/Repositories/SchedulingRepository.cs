using Dentology.Domain.Scheduling;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>Scheduling data of the current clinic (tenant filter). Never saves.</summary>
public sealed class SchedulingRepository(DentologyDbContext context) : ISchedulingRepository
{
    private static readonly AppointmentStatus[] FreeStatuses = [AppointmentStatus.Cancelled, AppointmentStatus.NoShow];

    public async Task<IReadOnlyList<Chair>> GetChairsAsync(Guid? branchId, CancellationToken cancellationToken = default)
        => await context.Chairs
            .Where(c => branchId == null || c.BranchId == branchId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Chair?> GetChairAsync(Guid id, CancellationToken cancellationToken = default)
        => context.Chairs.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task AddChairAsync(Chair chair, CancellationToken cancellationToken = default)
        => await context.Chairs.AddAsync(chair, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DentistSchedule>> GetSchedulesAsync(IReadOnlyCollection<Guid>? dentistIds, CancellationToken cancellationToken = default)
        => await context.DentistSchedules
            .Where(s => dentistIds == null || dentistIds.Contains(s.DentistId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Old periods are soft-deleted (the audit fields keep who changed the hours and when).</summary>
    public async Task ReplaceSchedulesAsync(Guid dentistId, IReadOnlyCollection<DentistSchedule> schedules, CancellationToken cancellationToken = default)
    {
        var current = await context.DentistSchedules.Where(s => s.DentistId == dentistId).ToListAsync(cancellationToken).ConfigureAwait(false);
        context.DentistSchedules.RemoveRange(current);
        await context.DentistSchedules.AddRangeAsync(schedules, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BlockedSlot>> GetBlocksAsync(Guid branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await context.BlockedSlots
            .Where(b => b.BranchId == branchId && b.StartsAt < to && from < b.EndsAt)
            .OrderBy(b => b.StartsAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<BlockedSlot?> GetBlockAsync(Guid id, CancellationToken cancellationToken = default)
        => context.BlockedSlots.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task AddBlockAsync(BlockedSlot block, CancellationToken cancellationToken = default)
        => await context.BlockedSlots.AddAsync(block, cancellationToken).ConfigureAwait(false);

    public void RemoveBlock(BlockedSlot block) => context.BlockedSlots.Remove(block);

    public async Task<IReadOnlyList<Appointment>> GetAppointmentsAsync(Guid branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await context.Appointments
            .Where(a => a.BranchId == branchId && a.StartsAt < to && from < a.EndsAt)
            .OrderBy(a => a.StartsAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Appointment>> GetPossibleConflictsAsync(
        Guid branchId,
        Guid? dentistId,
        Guid patientId,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
        => await context.Appointments
            .Where(a => (a.BranchId == branchId || (dentistId != null && a.DentistId == dentistId) || a.PatientId == patientId)
                && !FreeStatuses.Contains(a.Status)
                && a.StartsAt < to && from < a.EndsAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken = default)
        => context.Appointments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task AddAppointmentAsync(Appointment appointment, CancellationToken cancellationToken = default)
        => await context.Appointments.AddAsync(appointment, cancellationToken).ConfigureAwait(false);

    public async Task<int> NextAppointmentNumberAsync(CancellationToken cancellationToken = default)
    {
        var last = await context.Appointments.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .MaxAsync(a => (int?)a.Number, cancellationToken)
            .ConfigureAwait(false);
        return (last ?? 0) + 1;
    }

    public async Task AddStatusHistoryAsync(AppointmentStatusHistory history, CancellationToken cancellationToken = default)
        => await context.AppointmentStatusHistory.AddAsync(history, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AppointmentStatusHistory>> GetStatusHistoryAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => await context.AppointmentStatusHistory
            .Where(h => h.AppointmentId == appointmentId)
            .OrderBy(h => h.ChangedAt)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
