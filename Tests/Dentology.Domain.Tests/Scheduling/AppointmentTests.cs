using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Scheduling;

public class AppointmentTests
{
    private static readonly DateTime Ten = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Dentist = Guid.NewGuid();

    private static Appointment New(DateTime? start = null, DateTime? end = null)
        => new(51, Guid.NewGuid(), Guid.NewGuid(), Dentist, Guid.NewGuid(), start ?? Ten, end ?? Ten.AddHours(1), " Evaluación ");

    [Fact]
    public void New_IsScheduled_WithNumberAndTrimmedReason()
    {
        var appointment = New();

        Assert.Equal(AppointmentStatus.Scheduled, appointment.Status);
        Assert.Equal("CT-0051", Appointment.FormatNumber(appointment.Number));
        Assert.Equal("Evaluación", appointment.Reason);
    }

    [Fact]
    public void EndBeforeStart_IsRejected() => Assert.Throws<ArgumentException>(() => New(end: Ten));

    [Fact]
    public void LongerThanEightHours_IsRejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => New(end: Ten.AddHours(8).AddMinutes(5)));

    [Fact]
    public void OffTheFiveMinuteGrid_IsRejected() => Assert.Throws<ArgumentException>(() => New(start: Ten.AddMinutes(2)));

    [Fact]
    public void LocalTimes_AreRejected()
        => Assert.Throws<ArgumentException>(() => New(start: DateTime.SpecifyKind(Ten, DateTimeKind.Local)));

    [Fact]
    public void WithoutDentist_IsRejected()
        => Assert.Throws<ArgumentException>(() => new Appointment(1, Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, null, Ten, Ten.AddHours(1), null));

    [Fact]
    public void Move_ChangesTimeChairAndDentist()
    {
        var appointment = New();
        var chair = Guid.NewGuid();
        var dentist = Guid.NewGuid();

        appointment.Move(dentist, chair, Ten.AddHours(2), Ten.AddHours(3));

        Assert.Equal(Ten.AddHours(2), appointment.StartsAt);
        Assert.Equal(chair, appointment.ChairId);
        Assert.Equal(dentist, appointment.DentistId);
    }

    [Fact]
    public void Cancel_KeepsReasonAndFreesTheSlot()
    {
        var appointment = New();

        appointment.Cancel(" Viaje del paciente ", Ten);

        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal("Viaje del paciente", appointment.CancellationReason);
        Assert.False(appointment.Status.HoldsTime());
    }

    [Fact]
    public void Cancel_NeedsAReason() => Assert.ThrowsAny<ArgumentException>(() => New().Cancel(" ", Ten));

    [Fact]
    public void Cancelled_CannotMoveOrCancelAgain()
    {
        var appointment = New();
        appointment.Cancel("No viene", Ten);

        Assert.Throws<InvalidOperationException>(() => appointment.Move(Dentist, null, Ten, Ten.AddHours(1)));
        Assert.Throws<InvalidOperationException>(() => appointment.Cancel("Otra vez", Ten));
    }
}
