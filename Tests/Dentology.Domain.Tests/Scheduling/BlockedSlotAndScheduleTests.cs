using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Scheduling;

public class BlockedSlotAndScheduleTests
{
    private static readonly DateTime Noon = new(2026, 12, 14, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Block_ChairAndDentistTogether_IsRejected()
        => Assert.Throws<ArgumentException>(() => new BlockedSlot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Noon, Noon.AddHours(1), "X"));

    [Fact]
    public void Block_NeedsAReasonAndARange()
    {
        Assert.ThrowsAny<ArgumentException>(() => new BlockedSlot(Guid.NewGuid(), null, null, Noon, Noon.AddHours(1), " "));
        Assert.Throws<ArgumentException>(() => new BlockedSlot(Guid.NewGuid(), null, null, Noon, Noon, "Feriado"));
    }

    [Fact]
    public void Schedule_EndBeforeStart_IsRejected()
        => Assert.Throws<ArgumentException>(() => new DentistSchedule(Guid.NewGuid(), Guid.NewGuid(), DayOfWeek.Monday, new TimeOnly(12, 0), new TimeOnly(8, 0)));

    [Fact]
    public void Schedule_OverlappingPeriods_AreRejected_EvenAtDifferentBranches()
    {
        var dentist = Guid.NewGuid();
        DentistSchedule[] week =
        [
            new(dentist, Guid.NewGuid(), DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
            new(dentist, Guid.NewGuid(), DayOfWeek.Monday, new TimeOnly(11, 0), new TimeOnly(15, 0)),
        ];

        Assert.Throws<ArgumentException>(() => DentistSchedule.EnsureNoOverlap(week));
    }

    [Fact]
    public void Schedule_SplitShift_IsFine()
    {
        var dentist = Guid.NewGuid();
        var branch = Guid.NewGuid();
        DentistSchedule[] week =
        [
            new(dentist, branch, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
            new(dentist, branch, DayOfWeek.Monday, new TimeOnly(12, 0), new TimeOnly(17, 0)),
            new(dentist, branch, DayOfWeek.Tuesday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
        ];

        DentistSchedule.EnsureNoOverlap(week);
    }

    [Fact]
    public void Chair_NeedsAName()
    {
        Assert.ThrowsAny<ArgumentException>(() => new Chair(Guid.NewGuid(), " "));
        Assert.Equal("Sillón 01", new Chair(Guid.NewGuid(), " Sillón 01 ").Name);
    }
}
