using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Scheduling;

/// <summary>Each status change of <see cref="Appointment"/>: what it records and what it refuses.</summary>
public class AppointmentLifecycleTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Dentist = Guid.NewGuid();
    private static readonly Guid Chair = Guid.NewGuid();

    private static Appointment Booked(Guid? chair = null)
        => new(1, Guid.NewGuid(), Guid.NewGuid(), Dentist, chair ?? Chair, Start, Start.AddHours(1), "Limpieza");

    [Fact]
    public void Booked_RecordsTheCreation()
    {
        var appointment = Booked();

        var history = appointment.Booked(Start.AddDays(-1));

        Assert.Null(history.FromStatus);
        Assert.Equal(AppointmentStatus.Scheduled, history.ToStatus);
        Assert.Equal(appointment.Id, history.AppointmentId);
    }

    [Fact]
    public void Confirm_ScheduledToConfirmed()
    {
        var appointment = Booked();

        var history = appointment.Confirm(Start.AddHours(-20));

        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.Equal(AppointmentStatus.Scheduled, history.FromStatus);
        Assert.Equal(AppointmentStatus.Confirmed, history.ToStatus);
    }

    [Fact]
    public void CheckIn_FromScheduled_StartsTheWaitTimer()
    {
        var appointment = Booked();
        var arrival = Start.AddMinutes(-5);

        appointment.CheckIn(arrival);

        Assert.Equal(AppointmentStatus.InWaitingRoom, appointment.Status);
        Assert.Equal(arrival, appointment.CheckedInAt);
    }

    [Fact]
    public void CheckIn_FromConfirmed()
    {
        var appointment = Booked();
        appointment.Confirm(Start.AddHours(-20));

        var history = appointment.CheckIn(Start);

        Assert.Equal(AppointmentStatus.Confirmed, history.FromStatus);
        Assert.Equal(AppointmentStatus.InWaitingRoom, appointment.Status);
    }

    [Fact]
    public void StartTreatment_FromTheWaitingRoom_StartsTheChairTimer()
    {
        var appointment = Booked();
        appointment.CheckIn(Start);

        appointment.StartTreatment(Start.AddMinutes(12));

        Assert.Equal(AppointmentStatus.InTreatment, appointment.Status);
        Assert.Equal(Start.AddMinutes(12), appointment.TreatmentStartedAt);
    }

    [Fact]
    public void StartTreatment_WithoutAChair_IsRefused()
    {
        var appointment = new Appointment(1, Guid.NewGuid(), Guid.NewGuid(), Dentist, null, Start, Start.AddHours(1), null);
        appointment.CheckIn(Start);

        Assert.Throws<InvalidOperationException>(() => appointment.StartTreatment(Start));
        Assert.Equal(AppointmentStatus.InWaitingRoom, appointment.Status);
    }

    [Fact]
    public void StartTreatment_BeforeCheckIn_IsRefused()
        => Assert.Throws<InvalidOperationException>(() => Booked().StartTreatment(Start));

    [Fact]
    public void ClosingTheNote_SendsToBilling_ThenComplete()
    {
        var appointment = Booked();
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start);
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(new ClinicalNoteContent(null, null, "Revisión"), [], noCharge: true);

        note.Close(appointment, Dentist, Start.AddHours(1));
        Assert.Equal(AppointmentStatus.PendingPayment, appointment.Status);

        appointment.Complete(Start.AddHours(1));
        Assert.Equal(AppointmentStatus.Completed, appointment.Status);
    }

    [Fact]
    public void SendToBilling_WithoutAClosedNote_IsRefused()
    {
        var appointment = Booked();
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start);
        var draft = ClinicalNote.Start(appointment);

        Assert.Throws<InvalidOperationException>(() => appointment.SendToBilling(draft, Start.AddHours(1)));
        Assert.Equal(AppointmentStatus.InTreatment, appointment.Status);
    }

    [Fact]
    public void Cancel_RecordsTheReasonInTheHistory()
    {
        var appointment = Booked();

        var history = appointment.Cancel("  Viaje  ", Start.AddDays(-1));

        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal("Viaje", history.Comment);
        Assert.Equal("Viaje", appointment.CancellationReason);
    }

    [Fact]
    public void Cancel_InTheWaitingRoom_IsRefused()
    {
        var appointment = Booked();
        appointment.CheckIn(Start);

        Assert.Throws<InvalidOperationException>(() => appointment.Cancel("Se fue", Start));
    }

    [Fact]
    public void NoShow_AfterTheStart_RecordsTheReason()
    {
        var appointment = Booked();

        var history = appointment.MarkNoShow("No contestó", Start.AddMinutes(20));

        Assert.Equal(AppointmentStatus.NoShow, appointment.Status);
        Assert.Equal("No contestó", appointment.NoShowReason);
        Assert.Equal("No contestó", history.Comment);
    }

    [Fact]
    public void NoShow_BeforeTheStart_IsRefused()
    {
        var appointment = Booked();

        Assert.Throws<InvalidOperationException>(() => appointment.MarkNoShow("No vino", Start.AddMinutes(-1)));
        Assert.Equal(AppointmentStatus.Scheduled, appointment.Status);
    }

    [Fact]
    public void NoShow_NeedsAReason()
        => Assert.ThrowsAny<ArgumentException>(() => Booked().MarkNoShow(" ", Start.AddHours(1)));

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    public void FinalStatuses_RefuseEveryChange(AppointmentStatus final)
    {
        var appointment = Booked();
        if (final == AppointmentStatus.Cancelled)
        {
            appointment.Cancel("Viaje", Start);
        }
        else
        {
            appointment.MarkNoShow("No vino", Start.AddHours(1));
        }

        Assert.Throws<InvalidOperationException>(() => appointment.Confirm(Start));
        Assert.Throws<InvalidOperationException>(() => appointment.CheckIn(Start));
        Assert.Throws<InvalidOperationException>(() => appointment.Move(Dentist, Chair, Start.AddDays(1), Start.AddDays(1).AddHours(1)));
    }

    [Fact]
    public void WalkIn_StartsInTheWaitingRoom_WithoutDentistOrChair()
    {
        var arrival = new DateTime(2026, 12, 14, 14, 7, 0, DateTimeKind.Utc);

        var (appointment, history) = Appointment.WalkIn(5, Guid.NewGuid(), Guid.NewGuid(), null, null, Start.AddMinutes(5), Start.AddMinutes(35), "Dolor dental", arrival);

        Assert.True(appointment.IsWalkIn);
        Assert.Equal(AppointmentStatus.InWaitingRoom, appointment.Status);
        Assert.Equal(arrival, appointment.CheckedInAt);
        Assert.Null(appointment.DentistId);
        Assert.Null(history.FromStatus);
        Assert.Equal(AppointmentStatus.InWaitingRoom, history.ToStatus);
    }

    [Fact]
    public void Assign_InTheWaitingRoom_ThenTreatmentCanStart()
    {
        var (appointment, _) = Appointment.WalkIn(5, Guid.NewGuid(), Guid.NewGuid(), null, null, Start, Start.AddMinutes(30), null, Start);

        appointment.Assign(Dentist, Chair);
        appointment.StartTreatment(Start.AddMinutes(10));

        Assert.Equal(Dentist, appointment.DentistId);
        Assert.Equal(AppointmentStatus.InTreatment, appointment.Status);
    }

    [Fact]
    public void Assign_InTreatment_IsRefused()
    {
        var appointment = Booked();
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start);

        Assert.Throws<InvalidOperationException>(() => appointment.Assign(Dentist, null));
    }

    [Fact]
    public void Transitions_NeedUtc()
        => Assert.Throws<ArgumentException>(() => Booked().Confirm(new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Local)));
}
