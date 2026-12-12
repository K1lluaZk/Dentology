namespace Dentology.Domain.Scheduling;

/// <summary>Appointment lifecycle (work plan §9). Allowed changes: <see cref="StateMachines.AppointmentStateMachine"/>.</summary>
public enum AppointmentStatus
{
    Scheduled,
    Confirmed,
    InWaitingRoom,
    InTreatment,
    PendingPayment,
    Completed,
    Cancelled,
    NoShow,
}

public static class AppointmentStatuses
{
    /// <summary>Statuses that hold the chair, the dentist and the patient (everything but Cancelled and NoShow).</summary>
    public static bool HoldsTime(this AppointmentStatus status) => status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow);

    /// <summary>Only appointments that have not started can be moved or cancelled.</summary>
    public static bool IsPending(this AppointmentStatus status) => status is AppointmentStatus.Scheduled or AppointmentStatus.Confirmed;

    /// <summary>Dentist and chair can change until treatment starts.</summary>
    public static bool CanBeAssigned(this AppointmentStatus status) => status.IsPending() || status == AppointmentStatus.InWaitingRoom;
}
