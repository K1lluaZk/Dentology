namespace Dentology.Domain.Scheduling;

/// <summary>Chairs, working hours, blocked slots and appointments of the current clinic. Never saves.</summary>
public interface ISchedulingRepository
{
    Task<IReadOnlyList<Chair>> GetChairsAsync(Guid? branchId, CancellationToken cancellationToken = default);

    Task<Chair?> GetChairAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddChairAsync(Chair chair, CancellationToken cancellationToken = default);

    /// <summary>Working periods of these dentists (all of the clinic's when null).</summary>
    Task<IReadOnlyList<DentistSchedule>> GetSchedulesAsync(IReadOnlyCollection<Guid>? dentistIds, CancellationToken cancellationToken = default);

    /// <summary>Replaces every working period of the dentist.</summary>
    Task ReplaceSchedulesAsync(Guid dentistId, IReadOnlyCollection<DentistSchedule> schedules, CancellationToken cancellationToken = default);

    /// <summary>Blocks of the branch overlapping [from, to).</summary>
    Task<IReadOnlyList<BlockedSlot>> GetBlocksAsync(Guid branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<BlockedSlot?> GetBlockAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddBlockAsync(BlockedSlot block, CancellationToken cancellationToken = default);

    void RemoveBlock(BlockedSlot block);

    /// <summary>Appointments of the branch overlapping [from, to), every status.</summary>
    Task<IReadOnlyList<Appointment>> GetAppointmentsAsync(Guid branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Appointments overlapping [from, to) that could collide with a slot: same branch, or same dentist
    /// or same patient at any branch.
    /// </summary>
    Task<IReadOnlyList<Appointment>> GetPossibleConflictsAsync(
        Guid branchId,
        Guid? dentistId,
        Guid patientId,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default);

    Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAppointmentAsync(Appointment appointment, CancellationToken cancellationToken = default);

    Task<int> NextAppointmentNumberAsync(CancellationToken cancellationToken = default);

    Task AddStatusHistoryAsync(AppointmentStatusHistory history, CancellationToken cancellationToken = default);

    /// <summary>Status changes of the appointment, oldest first.</summary>
    Task<IReadOnlyList<AppointmentStatusHistory>> GetStatusHistoryAsync(Guid appointmentId, CancellationToken cancellationToken = default);
}
