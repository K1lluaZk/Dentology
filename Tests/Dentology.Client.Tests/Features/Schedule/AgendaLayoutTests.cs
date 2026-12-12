using Dentology.Client.Features.Schedule;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Tests.Features.Schedule;

public class AgendaLayoutTests
{
    private static readonly DateOnly Day = FakeSchedulingApi.Monday;

    [Fact]
    public void HourRange_DefaultsTo8To14()
        => Assert.Equal((8, 14), AgendaLayout.HourRange(FakeSchedulingApi.Day([], [])));

    [Fact]
    public void HourRange_WidensToTheDaysWorkingPeriodsAndAppointments()
    {
        var agenda = FakeSchedulingApi.Day([FakeSchedulingApi.Appointment("Late", FakeSchedulingApi.Carlos, null, 18, 45)], []) with
        {
            Dentists = [new AgendaDentistDto(FakeSchedulingApi.Carlos, "Dr. Carlos Méndez", [
                new WorkingPeriodDto(FakeSchedulingApi.BranchId, DayOfWeek.Monday, new TimeOnly(7, 30), new TimeOnly(12, 0)),
                new WorkingPeriodDto(FakeSchedulingApi.BranchId, DayOfWeek.Tuesday, new TimeOnly(6, 0), new TimeOnly(22, 0)),
            ])],
        };

        Assert.Equal((7, 19), AgendaLayout.HourRange(agenda));
    }

    [Theory]
    [InlineData(8, 0, 0)]
    [InlineData(9, 30, 96)]
    [InlineData(13, 15, 336)]
    public void Top_Is64PixelsPerHour(int hour, int minute, double expected)
        => Assert.Equal(expected, AgendaLayout.Top(Day, 8, FakeSchedulingApi.At(hour, minute)));

    [Fact]
    public void Height_HasAMinimum()
    {
        Assert.Equal(48, AgendaLayout.Height(Day, FakeSchedulingApi.At(9), FakeSchedulingApi.At(9, 45)));
        Assert.Equal(18, AgendaLayout.Height(Day, FakeSchedulingApi.At(9), FakeSchedulingApi.At(9, 5)));
    }

    [Theory]
    [InlineData(0, false, 8, 0)]
    [InlineData(70, false, 9, 0)] // 9:05.6 → nearest step
    [InlineData(80, false, 9, 15)] // 9:15
    [InlineData(80, true, 9, 15)]
    [InlineData(90, true, 9, 15)] // 9:24 → the step it falls in
    [InlineData(-30, false, 8, 0)] // above the grid
    [InlineData(10000, false, 13, 45)] // below the grid: last step
    public void SlotAt_SnapsTo15Minutes(double offsetY, bool floor, int hour, int minute)
        => Assert.Equal(FakeSchedulingApi.At(hour, minute), AgendaLayout.SlotAt(Day, 8, 14, offsetY, floor));

    [Fact]
    public void Columns_AddANoChairColumnOnlyWhenNeeded()
    {
        var withChairs = FakeSchedulingApi.Day([FakeSchedulingApi.Appointment("A", FakeSchedulingApi.Carlos, FakeSchedulingApi.Chair1, 9, 60)], []);
        var withoutChair = FakeSchedulingApi.Day([FakeSchedulingApi.Appointment("B", FakeSchedulingApi.Carlos, null, 9, 60)], []);

        Assert.Equal(["Sillón 01", "Sillón 02"], AgendaLayout.Columns(withChairs, "Sin sillón").Select(c => c.Name));
        Assert.Equal("Dr. Carlos Méndez", AgendaLayout.Columns(withChairs, "Sin sillón")[0].Dentists);
        Assert.Equal(["Sillón 01", "Sillón 02", "Sin sillón"], AgendaLayout.Columns(withoutChair, "Sin sillón").Select(c => c.Name));
    }

    [Theory]
    [InlineData("Scheduled", "status-scheduled")]
    [InlineData("InWaitingRoom", "status-in-waiting-room")]
    [InlineData("NoShow", "status-no-show")]
    public void StatusClass_IsKebabCase(string status, string expected)
        => Assert.Equal(expected, AgendaLayout.StatusClass(status));
}
