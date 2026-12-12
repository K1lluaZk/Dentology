using Dentology.Domain.Scheduling;
using Dentology.Domain.StateMachines;

namespace Dentology.Domain.Tests.StateMachines;

public class AppointmentStateMachineTests
{
    /// <summary>Work plan §9.2, row by row.</summary>
    public static readonly TheoryData<AppointmentStatus, AppointmentStatus> Allowed = new()
    {
        { AppointmentStatus.Scheduled, AppointmentStatus.Confirmed },
        { AppointmentStatus.Scheduled, AppointmentStatus.InWaitingRoom },
        { AppointmentStatus.Confirmed, AppointmentStatus.InWaitingRoom },
        { AppointmentStatus.InWaitingRoom, AppointmentStatus.InTreatment },
        { AppointmentStatus.InTreatment, AppointmentStatus.PendingPayment },
        { AppointmentStatus.PendingPayment, AppointmentStatus.Completed },
        { AppointmentStatus.Scheduled, AppointmentStatus.Cancelled },
        { AppointmentStatus.Confirmed, AppointmentStatus.Cancelled },
        { AppointmentStatus.Scheduled, AppointmentStatus.NoShow },
        { AppointmentStatus.Confirmed, AppointmentStatus.NoShow },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void AllowedTransition(AppointmentStatus from, AppointmentStatus to)
        => Assert.True(AppointmentStateMachine.CanChange(from, to));

    [Fact]
    public void EveryOtherTransition_IsRefused()
    {
        var allowed = Allowed.Select(row => ((AppointmentStatus)row[0], (AppointmentStatus)row[1])).ToHashSet();
        foreach (var from in Enum.GetValues<AppointmentStatus>())
        {
            foreach (var to in Enum.GetValues<AppointmentStatus>())
            {
                Assert.Equal(allowed.Contains((from, to)), AppointmentStateMachine.CanChange(from, to));
            }
        }
    }

    [Theory]
    [InlineData(AppointmentStatus.Completed)]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    public void FinalStatuses_GoNowhere(AppointmentStatus status)
        => Assert.Empty(AppointmentStateMachine.NextFrom(status));

    [Fact]
    public void EnsureCanChange_ThrowsOnARefusedTransition()
        => Assert.Throws<InvalidOperationException>(
            () => AppointmentStateMachine.EnsureCanChange(AppointmentStatus.Scheduled, AppointmentStatus.InTreatment));
}
