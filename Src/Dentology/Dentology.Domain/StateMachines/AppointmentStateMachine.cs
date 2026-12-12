using Dentology.Domain.Scheduling;

namespace Dentology.Domain.StateMachines;

/// <summary>
/// Allowed status changes of an appointment (work plan §9.2). Cancelled and NoShow are final:
/// rescheduling them means booking a new appointment.
/// </summary>
public static class AppointmentStateMachine
{
    private static readonly Dictionary<AppointmentStatus, AppointmentStatus[]> Next =
        new Dictionary<AppointmentStatus, AppointmentStatus[]>
        {
            [AppointmentStatus.Scheduled] =
                [AppointmentStatus.Confirmed, AppointmentStatus.InWaitingRoom, AppointmentStatus.Cancelled, AppointmentStatus.NoShow],
            [AppointmentStatus.Confirmed] = [AppointmentStatus.InWaitingRoom, AppointmentStatus.Cancelled, AppointmentStatus.NoShow],
            [AppointmentStatus.InWaitingRoom] = [AppointmentStatus.InTreatment],
            [AppointmentStatus.InTreatment] = [AppointmentStatus.PendingPayment],
            [AppointmentStatus.PendingPayment] = [AppointmentStatus.Completed],
            [AppointmentStatus.Completed] = [],
            [AppointmentStatus.Cancelled] = [],
            [AppointmentStatus.NoShow] = [],
        };

    public static bool CanChange(AppointmentStatus from, AppointmentStatus to)
        => Next.TryGetValue(from, out var allowed) && allowed.Contains(to);

    /// <summary>Where an appointment in <paramref name="from"/> can go next (empty for final statuses).</summary>
    public static IReadOnlyList<AppointmentStatus> NextFrom(AppointmentStatus from)
        => Next.TryGetValue(from, out var allowed) ? allowed : [];

    public static void EnsureCanChange(AppointmentStatus from, AppointmentStatus to)
    {
        if (!CanChange(from, to))
        {
            throw new InvalidOperationException($"An appointment cannot go from {from} to {to}.");
        }
    }
}
