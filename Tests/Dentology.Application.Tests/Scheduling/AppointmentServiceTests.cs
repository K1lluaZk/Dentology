using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Scheduling;

public class AppointmentServiceTests
{
    private readonly SchedulingFixture _clinic = new();

    [Fact]
    public async Task Create_FreeSlot_BooksInLocalTimeAndStoresUtc()
    {
        var dto = await _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10));

        var stored = Assert.Single(_clinic.Appointments);
        Assert.Equal(SchedulingFixture.Utc(10), stored.StartsAt);
        Assert.Equal(SchedulingFixture.Utc(11), stored.EndsAt);
        Assert.Equal(SchedulingFixture.Local(10), dto.Start);
        Assert.Equal(SchedulingFixture.Local(11), dto.End);
        Assert.Equal("CT-0001", dto.Number);
        Assert.Equal("Camila Vargas", dto.PatientName);
        Assert.Equal("HC-0001", dto.PatientRecordNumber);
        Assert.Equal(2, dto.PatientAlertCount);
        Assert.Equal("Dr. Carlos Méndez", dto.DentistName);
        Assert.Equal("Sillón 01", dto.ChairName);
        Assert.Equal(nameof(AppointmentStatus.Scheduled), dto.Status);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task Create_ChairTaken_IsAConflictNamingTheAppointment()
    {
        var existing = _clinic.Book(_clinic.Luis.Id, _clinic.OtherDentist, _clinic.Chairs[0], 10);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10, minute: 30)));

        Assert.Equal(SchedulingErrorCodes.ChairBusy, error.Code);
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(existing.Id, error.Extensions["conflictWithId"]);
        _clinic.VerifySaved(Times.Never());
    }

    [Fact]
    public async Task Create_DentistBusyInAnotherChair_IsAConflict()
    {
        _clinic.Book(_clinic.Luis.Id, _clinic.Dentist, _clinic.Chairs[1], 10);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10)));

        Assert.Equal(SchedulingErrorCodes.DentistBusy, error.Code);
    }

    [Fact]
    public async Task Create_RightAfterAnotherAppointment_IsAllowed()
    {
        _clinic.Book(_clinic.Luis.Id, _clinic.Dentist, _clinic.Chairs[0], 9);

        await _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10));

        Assert.Equal(2, _clinic.Appointments.Count);
    }

    [Fact]
    public async Task Create_InABlockedSlot_IsAConflict()
    {
        _clinic.Blocks.Add(new BlockedSlot(_clinic.Branch.Id, null, null, SchedulingFixture.Utc(8), SchedulingFixture.Utc(12), "Fumigación"));

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10)));

        Assert.Equal(SchedulingErrorCodes.SlotBlocked, error.Code);
    }

    [Fact]
    public async Task Create_OutsideTheDentistsHours_IsAConflict()
    {
        _clinic.Schedules.Add(new DentistSchedule(_clinic.Dentist.Id, _clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)));

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 12)));

        Assert.Equal(SchedulingErrorCodes.OutsideWorkingHours, error.Code);
    }

    [Theory]
    [InlineData(2026, 12, 11, 10, 0, 60)] // yesterday
    [InlineData(2026, 12, 14, 10, 7, 60)] // off the 5-minute grid
    [InlineData(2026, 12, 14, 10, 0, 42)] // length off the grid
    [InlineData(2026, 12, 14, 23, 30, 60)] // crosses midnight
    public async Task Create_InvalidTime_IsRejected(int year, int month, int day, int hour, int minute, int duration)
    {
        var request = Request(_clinic.Camila.Id, 10);
        request.Start = new DateTime(year, month, day, hour, minute, 0);
        request.DurationMinutes = duration;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.AppointmentService().CreateAsync(request));

        Assert.Equal(SchedulingErrorCodes.InvalidTime, error.Code);
    }

    [Fact]
    public async Task Create_EndingAtMidnight_IsAllowed()
    {
        var request = Request(_clinic.Camila.Id, 23);

        var dto = await _clinic.AppointmentService().CreateAsync(request);

        Assert.Equal(new DateTime(2026, 12, 15, 0, 0, 0), dto.End);
    }

    [Fact]
    public async Task Create_ChairOfAnotherBranch_IsRejected()
    {
        _clinic.Chairs.Add(new Chair(Guid.NewGuid(), "Sillón 09"));
        var request = Request(_clinic.Camila.Id, 10);
        request.ChairId = _clinic.Chairs[^1].Id;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.AppointmentService().CreateAsync(request));

        Assert.Equal(SchedulingErrorCodes.InvalidChair, error.Code);
    }

    [Fact]
    public async Task Create_WithAUserWhoIsNotADentist_IsRejected()
    {
        var request = Request(_clinic.Camila.Id, 10);
        request.DentistId = _clinic.Receptionist.Id;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.AppointmentService().CreateAsync(request));

        Assert.Equal(SchedulingErrorCodes.InvalidDentist, error.Code);
    }

    [Fact]
    public async Task Create_ByADentistForAnotherDentist_IsForbidden()
    {
        _clinic.SignInAs(_clinic.OtherDentist);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10)));

        Assert.Equal(SchedulingErrorCodes.NotYourAppointment, error.Code);
        Assert.Empty(_clinic.Appointments);
    }

    [Fact]
    public async Task Create_ByADentistForThemselves_IsAllowed()
    {
        _clinic.SignInAs(_clinic.Dentist);

        await _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10));

        Assert.Single(_clinic.Appointments);
    }

    [Fact]
    public async Task Reschedule_ToAFreeSlot_MovesIt()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var dto = await _clinic.AppointmentService().RescheduleAsync(appointment.Id, Move(_clinic.Chairs[1].Id, 13));

        Assert.Equal(SchedulingFixture.Utc(13), appointment.StartsAt);
        Assert.Equal(_clinic.Chairs[1].Id, appointment.ChairId);
        Assert.Equal("Sillón 02", dto.ChairName);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task Reschedule_OverlappingItsOwnOldTime_IsAllowed()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        await _clinic.AppointmentService().RescheduleAsync(appointment.Id, Move(_clinic.Chairs[0].Id, 10, minute: 30));

        Assert.Equal(SchedulingFixture.Utc(10, 30), appointment.StartsAt);
    }

    [Fact]
    public async Task Reschedule_OntoAnotherAppointment_IsAConflictAndKeepsTheOldTime()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        _clinic.Book(_clinic.Luis.Id, _clinic.OtherDentist, _clinic.Chairs[1], 13);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.AppointmentService().RescheduleAsync(appointment.Id, Move(_clinic.Chairs[1].Id, 13)));

        Assert.Equal(SchedulingErrorCodes.ChairBusy, error.Code);
        Assert.Equal(SchedulingFixture.Utc(10), appointment.StartsAt);
        _clinic.VerifySaved(Times.Never());
    }

    [Fact]
    public async Task Reschedule_IntoTheSlotOfACancelledAppointment_IsAllowed()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        var cancelled = _clinic.Book(_clinic.Luis.Id, _clinic.Dentist, _clinic.Chairs[0], 13);
        cancelled.Cancel("El paciente viajó", DateTime.UtcNow);

        await _clinic.AppointmentService().RescheduleAsync(appointment.Id, Move(_clinic.Chairs[0].Id, 13));

        Assert.Equal(SchedulingFixture.Utc(13), appointment.StartsAt);
    }

    [Fact]
    public async Task Reschedule_ACancelledAppointment_IsAConflict()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        appointment.Cancel("Viaje", DateTime.UtcNow);

        var error = await Assert.ThrowsAsync<ConflictException>(
            () => _clinic.AppointmentService().RescheduleAsync(appointment.Id, Move(_clinic.Chairs[0].Id, 13)));

        Assert.Equal(SchedulingErrorCodes.AppointmentNotPending, error.Code);
    }

    [Fact]
    public async Task Reschedule_AnotherDentistsAppointment_ByADentist_IsForbidden()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        _clinic.SignInAs(_clinic.OtherDentist);
        var request = Move(_clinic.Chairs[0].Id, 13);
        request.DentistId = _clinic.OtherDentist.Id;

        await Assert.ThrowsAsync<ForbiddenException>(() => _clinic.AppointmentService().RescheduleAsync(appointment.Id, request));
    }

    [Fact]
    public async Task Reschedule_UnknownAppointment_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(
            () => _clinic.AppointmentService().RescheduleAsync(Guid.NewGuid(), Move(_clinic.Chairs[0].Id, 13)));

    [Fact]
    public async Task Create_RecordsTheBookingAndNotifiesTheBranch()
    {
        var dto = await _clinic.AppointmentService().CreateAsync(Request(_clinic.Camila.Id, 10));

        var history = Assert.Single(_clinic.History);
        Assert.Null(history.FromStatus);
        Assert.Equal(AppointmentStatus.Scheduled, history.ToStatus);
        Assert.Equal((_clinic.Branch.Id, SchedulingFixture.Monday, (Guid?)dto.Id), Assert.Single(_clinic.Notifications));
    }

    [Fact]
    public async Task Reschedule_ToAnotherDay_NotifiesBothDays()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        var request = Move(_clinic.Chairs[0].Id, 10);
        request.Start = request.Start.AddDays(1);

        await _clinic.AppointmentService().RescheduleAsync(appointment.Id, request);

        Assert.Equal([SchedulingFixture.Monday.AddDays(1), SchedulingFixture.Monday], _clinic.Notifications.Select(n => n.Date));
    }

    [Fact]
    public async Task WalkIn_StartsNowInTheWaitingRoom_WithoutDentist()
    {
        _clinic.Time.Advance(TimeSpan.FromMinutes(7)); // 11:07 local

        var dto = await _clinic.AppointmentService().WalkInAsync(new WalkInRequest
        {
            PatientId = _clinic.Luis.Id,
            BranchId = _clinic.Branch.Id,
            Reason = "Dolor dental",
        });

        Assert.True(dto.IsWalkIn);
        Assert.Equal(nameof(AppointmentStatus.InWaitingRoom), dto.Status);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 5, 0), dto.Start);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 35, 0), dto.End);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 7, 0), dto.CheckedInAt);
        Assert.Null(dto.DentistId);
        Assert.Equal(AppointmentStatus.InWaitingRoom, Assert.Single(_clinic.History).ToStatus);
    }

    [Fact]
    public async Task WalkIn_ForAPatientInTreatmentElsewhere_IsAConflict()
    {
        _clinic.Book(_clinic.Luis.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(() => _clinic.AppointmentService().WalkInAsync(new WalkInRequest
        {
            PatientId = _clinic.Luis.Id,
            BranchId = _clinic.Branch.Id,
        }));

        Assert.Equal(SchedulingErrorCodes.PatientBusy, error.Code);
    }

    [Fact]
    public async Task Assign_AWalkIn_SetsDentistAndChair()
    {
        var (walkIn, _) = Appointment.WalkIn(1, _clinic.Luis.Id, _clinic.Branch.Id, null, null, SchedulingFixture.TodayUtc(11), SchedulingFixture.TodayUtc(11, 30), null, SchedulingFixture.TodayUtc(11));
        _clinic.Appointments.Add(walkIn);

        var dto = await _clinic.AppointmentService().AssignAsync(walkIn.Id, new AssignAppointmentRequest
        {
            DentistId = _clinic.OtherDentist.Id,
            ChairId = _clinic.Chairs[1].Id,
        });

        Assert.Equal("Dra. Ana Gómez", dto.DentistName);
        Assert.Equal("Sillón 02", dto.ChairName);
    }

    [Fact]
    public async Task Assign_ToABusyChair_IsAConflict()
    {
        var busy = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 11, today: true);
        var (walkIn, _) = Appointment.WalkIn(2, _clinic.Luis.Id, _clinic.Branch.Id, null, null, SchedulingFixture.TodayUtc(11), SchedulingFixture.TodayUtc(11, 30), null, SchedulingFixture.TodayUtc(11));
        _clinic.Appointments.Add(walkIn);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(() => _clinic.AppointmentService().AssignAsync(
            walkIn.Id,
            new AssignAppointmentRequest { ChairId = _clinic.Chairs[0].Id }));

        Assert.Equal(SchedulingErrorCodes.ChairBusy, error.Code);
        Assert.Equal(busy.Id, error.Extensions["conflictWithId"]);
    }

    private CreateAppointmentRequest Request(Guid patientId, int hour, int minute = 0) => new()
    {
        PatientId = patientId,
        BranchId = _clinic.Branch.Id,
        DentistId = _clinic.Dentist.Id,
        ChairId = _clinic.Chairs[0].Id,
        Start = SchedulingFixture.Local(hour, minute),
        DurationMinutes = 60,
        Reason = "Limpieza",
    };

    private RescheduleAppointmentRequest Move(Guid chairId, int hour, int minute = 0) => new()
    {
        DentistId = _clinic.Dentist.Id,
        ChairId = chairId,
        Start = SchedulingFixture.Local(hour, minute),
        DurationMinutes = 60,
    };
}
