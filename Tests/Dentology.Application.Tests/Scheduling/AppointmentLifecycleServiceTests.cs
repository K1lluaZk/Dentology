using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Scheduling;

/// <summary>"Now" is Saturday 2026-12-12 11:00 local; <c>today: true</c> books on that day.</summary>
public class AppointmentLifecycleServiceTests
{
    private readonly SchedulingFixture _clinic = new();

    [Fact]
    public async Task Confirm_RecordsHistoryAndNotifies()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var dto = await _clinic.Lifecycle().ConfirmAsync(appointment.Id);

        Assert.Equal(nameof(AppointmentStatus.Confirmed), dto.Status);
        var history = Assert.Single(_clinic.History);
        Assert.Equal(AppointmentStatus.Scheduled, history.FromStatus);
        Assert.Equal((_clinic.Branch.Id, SchedulingFixture.Monday, (Guid?)appointment.Id), Assert.Single(_clinic.Notifications));
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task CheckIn_Today_StartsTheTimer()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);

        var dto = await _clinic.Lifecycle().CheckInAsync(appointment.Id);

        Assert.Equal(nameof(AppointmentStatus.InWaitingRoom), dto.Status);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 0, 0), dto.CheckedInAt);
    }

    [Fact]
    public async Task CheckIn_AnotherDay_IsRefused()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.Lifecycle().CheckInAsync(appointment.Id));

        Assert.Equal(SchedulingErrorCodes.NotToday, error.Code);
        Assert.Empty(_clinic.History);
    }

    [Fact]
    public async Task StartTreatment_FromTheWaitingRoom()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);
        appointment.CheckIn(SchedulingFixture.TodayUtc(10, 50));

        var dto = await _clinic.Lifecycle().StartTreatmentAsync(appointment.Id);

        Assert.Equal(nameof(AppointmentStatus.InTreatment), dto.Status);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 0, 0), dto.TreatmentStartedAt);
    }

    [Fact]
    public async Task StartTreatment_WithoutAChair_AsksForAnAssignment()
    {
        var (walkIn, _) = Appointment.WalkIn(1, _clinic.Luis.Id, _clinic.Branch.Id, _clinic.Dentist.Id, null, SchedulingFixture.TodayUtc(11), SchedulingFixture.TodayUtc(11, 30), null, SchedulingFixture.TodayUtc(11));
        _clinic.Appointments.Add(walkIn);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.Lifecycle().StartTreatmentAsync(walkIn.Id));

        Assert.Equal(SchedulingErrorCodes.AssignmentRequired, error.Code);
    }

    [Fact]
    public async Task StartTreatment_BeforeCheckIn_IsAnInvalidTransition()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);

        var error = await Assert.ThrowsAsync<ConflictException>(() => _clinic.Lifecycle().StartTreatmentAsync(appointment.Id));

        Assert.Equal(SchedulingErrorCodes.InvalidTransition, error.Code);
    }

    [Fact]
    public async Task NoShow_AfterTheStart_KeepsTheReason()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 9, today: true);

        var dto = await _clinic.Lifecycle().MarkNoShowAsync(appointment.Id, new NoShowRequest { Reason = "No contestó" });

        Assert.Equal(nameof(AppointmentStatus.NoShow), dto.Status);
        Assert.Equal("No contestó", dto.NoShowReason);
    }

    [Fact]
    public async Task NoShow_BeforeTheStart_IsRefused()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => _clinic.Lifecycle().MarkNoShowAsync(appointment.Id, new NoShowRequest { Reason = "No vino" }));

        Assert.Equal(SchedulingErrorCodes.AppointmentNotStarted, error.Code);
    }

    [Fact]
    public async Task Cancel_WithAReason_FreesTheSlot()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var dto = await _clinic.Lifecycle().CancelAsync(appointment.Id, new CancelAppointmentRequest { Reason = "Enfermedad" });

        Assert.Equal(nameof(AppointmentStatus.Cancelled), dto.Status);
        Assert.Equal("Enfermedad", dto.CancellationReason);
        Assert.Equal("Enfermedad", Assert.Single(_clinic.History).Comment);
        await _clinic.AppointmentService().CreateAsync(new CreateAppointmentRequest
        {
            PatientId = _clinic.Luis.Id,
            BranchId = _clinic.Branch.Id,
            DentistId = _clinic.Dentist.Id,
            ChairId = _clinic.Chairs[0].Id,
            Start = SchedulingFixture.Local(10),
        });
    }

    [Fact]
    public async Task Cancel_WithoutAReason_IsRejected()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => _clinic.Lifecycle().CancelAsync(appointment.Id, new CancelAppointmentRequest { Reason = " " }));

        Assert.Equal(SchedulingErrorCodes.ReasonRequired, error.Code);
        Assert.Equal(AppointmentStatus.Scheduled, appointment.Status);
    }

    [Fact]
    public async Task Cancel_InTheWaitingRoom_IsNotPending()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);
        appointment.CheckIn(SchedulingFixture.TodayUtc(10, 55));

        var error = await Assert.ThrowsAsync<ConflictException>(
            () => _clinic.Lifecycle().CancelAsync(appointment.Id, new CancelAppointmentRequest { Reason = "Se fue" }));

        Assert.Equal(SchedulingErrorCodes.AppointmentNotPending, error.Code);
    }

    [Fact]
    public async Task AnotherDentistsAppointment_IsForbiddenForADentist()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        _clinic.SignInAs(_clinic.OtherDentist);

        await Assert.ThrowsAsync<ForbiddenException>(() => _clinic.Lifecycle().ConfirmAsync(appointment.Id));
    }

    [Fact]
    public async Task History_ListsChangesWithAuthorAndLocalTime()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        var booked = appointment.Booked(SchedulingFixture.TodayUtc(9));
        booked.CreatedBy = _clinic.Receptionist.Id.ToString();
        _clinic.History.Add(booked);
        await _clinic.Lifecycle().ConfirmAsync(appointment.Id);
        _clinic.History[^1].CreatedBy = "system";

        var history = await _clinic.Lifecycle().GetHistoryAsync(appointment.Id);

        Assert.Equal(2, history.Count);
        Assert.Equal(new AppointmentHistoryDto(null, "Scheduled", new DateTime(2026, 12, 12, 9, 0, 0), "Laura Peña", null), history[0]);
        Assert.Equal("Confirmed", history[1].ToStatus);
        Assert.Null(history[1].ChangedBy);
    }

    [Fact]
    public async Task UnknownAppointment_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() => _clinic.Lifecycle().ConfirmAsync(Guid.NewGuid()));
}
