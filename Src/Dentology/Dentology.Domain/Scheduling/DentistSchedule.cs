using Dentology.Domain.Core;

namespace Dentology.Domain.Scheduling;

/// <summary>
/// Horario del dentista: one working period on a weekday at a branch, in the branch's local time.
/// A day can have several periods (morning and afternoon).
/// </summary>
public sealed class DentistSchedule : BaseEntity
{
    private DentistSchedule()
    {
    }

    public DentistSchedule(Guid dentistId, Guid branchId, DayOfWeek dayOfWeek, TimeOnly startTime, TimeOnly endTime)
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("The end must be after the start.", nameof(endTime));
        }

        if (!Enum.IsDefined(dayOfWeek))
        {
            throw new ArgumentOutOfRangeException(nameof(dayOfWeek));
        }

        DentistId = dentistId;
        BranchId = branchId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        EndTime = endTime;
    }

    public Guid DentistId { get; private set; }

    public Guid BranchId { get; private set; }

    public DayOfWeek DayOfWeek { get; private set; }

    public TimeOnly StartTime { get; private set; }

    public TimeOnly EndTime { get; private set; }

    /// <summary>
    /// Fails when two periods of the same dentist on the same weekday overlap, even at different
    /// branches: a dentist cannot be in two places at once.
    /// </summary>
    public static void EnsureNoOverlap(IReadOnlyCollection<DentistSchedule> week)
    {
        ArgumentNullException.ThrowIfNull(week);
        foreach (var day in week.GroupBy(s => (s.DentistId, s.DayOfWeek)))
        {
            var ordered = day.OrderBy(s => s.StartTime).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                if (ordered[i].StartTime < ordered[i - 1].EndTime)
                {
                    throw new ArgumentException($"Working periods overlap on {day.Key.DayOfWeek}.", nameof(week));
                }
            }
        }
    }
}
