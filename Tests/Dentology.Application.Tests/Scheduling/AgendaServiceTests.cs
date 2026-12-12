using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Scheduling;

public class AgendaServiceTests
{
    private readonly SchedulingFixture _clinic = new();

    [Fact]
    public async Task GetDay_ShowsTheDayInLocalTime()
    {
        _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);
        _clinic.Blocks.Add(new BlockedSlot(_clinic.Branch.Id, _clinic.Chairs[1].Id, null, SchedulingFixture.Utc(12), SchedulingFixture.Utc(13), "Mantenimiento"));
        _clinic.Schedules.Add(new DentistSchedule(_clinic.Dentist.Id, _clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(14, 0)));

        var agenda = await _clinic.Agenda().GetDayAsync(SchedulingFixture.Monday, null);

        Assert.Equal(SchedulingFixture.Monday, agenda.Date);
        Assert.Equal(_clinic.Branch.Id, agenda.BranchId);
        Assert.Equal(["Sillón 01", "Sillón 02"], agenda.Chairs.Select(c => c.Name));
        Assert.Equal(["Dr. Carlos Méndez", "Dra. Ana Gómez"], agenda.Dentists.Select(d => d.FullName));
        Assert.Equal(new TimeOnly(8, 0), Assert.Single(agenda.Dentists[0].WorkingPeriods).Start);
        Assert.Equal(SchedulingFixture.Local(10), Assert.Single(agenda.Appointments).Start);
        Assert.Equal(SchedulingFixture.Local(12), Assert.Single(agenda.Blocks).Start);
    }

    [Fact]
    public async Task GetDay_WithoutADate_IsTodayInTheBranch()
    {
        var agenda = await _clinic.Agenda().GetDayAsync(null, null);

        Assert.Equal(new DateOnly(2026, 12, 12), agenda.Date);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 0, 0), agenda.Now);
    }

    [Fact]
    public async Task GetDay_HidesInactiveChairs()
    {
        _clinic.Chairs[1].Update("Sillón 02", 2, isActive: false);

        var agenda = await _clinic.Agenda().GetDayAsync(SchedulingFixture.Monday, null);

        Assert.Single(agenda.Chairs);
    }

    [Fact]
    public async Task GetDay_UnknownBranch_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() => _clinic.Agenda().GetDayAsync(SchedulingFixture.Monday, Guid.NewGuid()));

    [Fact]
    public async Task Block_FreeChair_IsStoredInUtc()
    {
        var dto = await _clinic.Agenda().BlockAsync(BlockRequest(_clinic.Chairs[0].Id, null, 12, 13));

        var block = Assert.Single(_clinic.Blocks);
        Assert.Equal(SchedulingFixture.Utc(12), block.StartsAt);
        Assert.Equal(SchedulingFixture.Local(12), dto.Start);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task Block_OverAnActiveAppointment_IsAConflict()
    {
        var appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10);

        var error = await Assert.ThrowsAsync<SchedulingConflictException>(
            () => _clinic.Agenda().BlockAsync(BlockRequest(null, null, 9, 12)));

        Assert.Equal(SchedulingErrorCodes.BlockCoversAppointments, error.Code);
        Assert.Equal(appointment.Id, error.Extensions["conflictWithId"]);
        Assert.Empty(_clinic.Blocks);
    }

    [Fact]
    public async Task Block_OverACancelledAppointment_IsAllowed()
    {
        _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10).Cancel("Viaje", DateTime.UtcNow);

        await _clinic.Agenda().BlockAsync(BlockRequest(null, null, 9, 12));

        Assert.Single(_clinic.Blocks);
    }

    [Fact]
    public async Task Block_ChairAndDentistTogether_IsRejected()
        => await Assert.ThrowsAsync<BusinessRuleException>(
            () => _clinic.Agenda().BlockAsync(BlockRequest(_clinic.Chairs[0].Id, _clinic.Dentist.Id, 12, 13)));

    [Fact]
    public async Task Block_ByADentistForAnotherDentist_IsForbidden()
    {
        _clinic.SignInAs(_clinic.OtherDentist);

        await Assert.ThrowsAsync<ForbiddenException>(() => _clinic.Agenda().BlockAsync(BlockRequest(null, _clinic.Dentist.Id, 12, 13)));
    }

    [Fact]
    public async Task Unblock_RemovesTheBlock()
    {
        var block = new BlockedSlot(_clinic.Branch.Id, null, null, SchedulingFixture.Utc(12), SchedulingFixture.Utc(13), "Reunión");
        _clinic.Blocks.Add(block);

        await _clinic.Agenda().UnblockAsync(block.Id);

        _clinic.Scheduling.Verify(s => s.RemoveBlock(block), Times.Once);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task Unblock_Unknown_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() => _clinic.Agenda().UnblockAsync(Guid.NewGuid()));

    private CreateBlockedSlotRequest BlockRequest(Guid? chairId, Guid? dentistId, int fromHour, int toHour) => new()
    {
        BranchId = _clinic.Branch.Id,
        ChairId = chairId,
        DentistId = dentistId,
        Start = SchedulingFixture.Local(fromHour),
        End = SchedulingFixture.Local(toHour),
        Reason = "Mantenimiento",
    };
}
