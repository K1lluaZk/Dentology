using Dentology.Client.Features.WaitingRoom;
using Dentology.Client.Tests.Features.Schedule;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Tests.Features.WaitingRoom;

public class WaitingRoomLayoutTests
{
    private static readonly DateTime Now = FakeSchedulingApi.At(10, 18);

    [Fact]
    public void SplitsTheDay_ByWhereEachPatientIs()
    {
        var mariana = Waiting("Mariana", 9, 56);
        var pablo = Waiting("Pablo", 10, 5);
        var camila = FakeSchedulingApi.Appointment("Camila", FakeSchedulingApi.Carlos, FakeSchedulingApi.Chair2, 9, 60, "InTreatment");
        var ana = FakeSchedulingApi.Appointment("Ana", FakeSchedulingApi.Ana, null, 11, 30, "Confirmed");
        var late = FakeSchedulingApi.Appointment("Rosa", FakeSchedulingApi.Ana, null, 10, 30);
        var cancelled = FakeSchedulingApi.Appointment("Juan", FakeSchedulingApi.Ana, null, 12, 30, "Cancelled");
        AppointmentDto[] day = [ana, pablo, camila, late, mariana, cancelled];

        Assert.Equal([mariana, pablo], WaitingRoomLayout.Waiting(day));
        Assert.Equal([camila], WaitingRoomLayout.InTreatment(day));
        Assert.Equal([late, ana], WaitingRoomLayout.Upcoming(day));
    }

    [Fact]
    public void WaitCountsWholeMinutesSinceArrival()
    {
        Assert.Equal(22, WaitingRoomLayout.WaitMinutes(Waiting("Mariana", 9, 56), Now));
        Assert.Equal(0, WaitingRoomLayout.WaitMinutes(Waiting("Reloj", 10, 20), Now));
    }

    [Fact]
    public void ReadyForTreatment_NeedsDentistAndChair()
    {
        var walkIn = Waiting("Pablo", 10, 5) with { DentistId = null, ChairId = null };

        Assert.False(WaitingRoomLayout.IsAssigned(walkIn));
        Assert.False(WaitingRoomLayout.IsAssigned(walkIn with { DentistId = FakeSchedulingApi.Ana }));
        Assert.True(WaitingRoomLayout.IsAssigned(walkIn with { DentistId = FakeSchedulingApi.Ana, ChairId = FakeSchedulingApi.Chair1 }));
    }

    [Theory]
    [InlineData("lucia", true)]
    [InlineData("ROSARIO", true)]
    [InlineData("HC-0001", true)]
    [InlineData("pablo", false)]
    [InlineData(" ", true)]
    public void Search_IgnoresCaseAndAccents(string search, bool matches)
        => Assert.Equal(matches, WaitingRoomLayout.Matches(Waiting("Lucía Rosario", 10, 12), search));

    [Fact]
    public void AWalkInStartsOnTheCurrentFiveMinuteStep()
        => Assert.Equal(FakeSchedulingApi.At(10, 15), WaitingRoomLayout.WalkInStart(Now.AddSeconds(42)));

    private static AppointmentDto Waiting(string name, int hour, int minute)
        => FakeSchedulingApi.Appointment(name, FakeSchedulingApi.Carlos, FakeSchedulingApi.Chair1, hour, 30, "InWaitingRoom") with
        {
            CheckedInAt = FakeSchedulingApi.At(hour, minute),
        };
}
