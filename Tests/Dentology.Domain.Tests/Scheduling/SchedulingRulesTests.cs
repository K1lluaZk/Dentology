using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Scheduling;

/// <summary>No double booking: chair, dentist, patient, blocked slots and working hours.</summary>
public class SchedulingRulesTests
{
    // Santo Domingo is UTC-4 all year: 10:00 local = 14:00 UTC. 2026-12-14 is a Monday.
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid OtherBranch = Guid.NewGuid();
    private static readonly Guid Chair1 = Guid.NewGuid();
    private static readonly Guid Chair2 = Guid.NewGuid();
    private static readonly Guid DrReyes = Guid.NewGuid();
    private static readonly Guid DraMendez = Guid.NewGuid();
    private static readonly Guid Camila = Guid.NewGuid();
    private static readonly Guid Luis = Guid.NewGuid();

    private static DateTime Local(int hour, int minute = 0) => new DateTime(2026, 12, 14, hour + 4, minute, 0, DateTimeKind.Utc);

    private static AppointmentSlot Slot(Guid? chair = null, Guid? dentist = null, Guid? patient = null, int from = 10, int to = 11, Guid? id = null, Guid? branch = null)
        => new(id, patient ?? Luis, branch ?? Branch, dentist ?? DrReyes, chair ?? Chair1, Local(from), Local(to));

    private static Appointment Existing(Guid? chair = null, Guid? dentist = null, Guid? patient = null, int from = 10, int to = 11, Guid? branch = null)
        => new(1, patient ?? Camila, branch ?? Branch, dentist ?? DraMendez, chair ?? Chair2, Local(from), Local(to), "Control");

    private static SchedulingCheck Check(AppointmentSlot slot, IEnumerable<Appointment>? appointments = null, IEnumerable<BlockedSlot>? blocks = null, IReadOnlyCollection<DentistSchedule>? schedules = null)
        => SchedulingRules.Check(slot, appointments ?? [], blocks ?? [], schedules ?? [], Zone);

    [Fact]
    public void FreeSlot_IsOk() => Assert.True(Check(Slot(), [Existing()]).IsOk);

    [Fact]
    public void SameChair_Overlapping_IsChairBusy()
    {
        var existing = Existing(chair: Chair1, from: 10, to: 11);

        var check = Check(Slot(chair: Chair1, from: 10, to: 12), [existing]);

        Assert.Equal(SchedulingConflict.ChairBusy, check.Conflict);
        Assert.Equal(existing.Id, check.WithId);
    }

    [Fact]
    public void SameDentist_OtherChair_IsDentistBusy()
        => Assert.Equal(SchedulingConflict.DentistBusy, Check(Slot(dentist: DraMendez), [Existing(dentist: DraMendez)]).Conflict);

    [Fact]
    public void SamePatient_OtherDentistAndChair_IsPatientBusy()
        => Assert.Equal(SchedulingConflict.PatientBusy, Check(Slot(patient: Camila), [Existing(patient: Camila)]).Conflict);

    [Fact]
    public void SameDentist_AtAnotherBranch_IsStillBusy()
        => Assert.Equal(SchedulingConflict.DentistBusy, Check(Slot(dentist: DraMendez), [Existing(dentist: DraMendez, branch: OtherBranch)]).Conflict);

    [Fact]
    public void BackToBack_IsNotAnOverlap()
    {
        Assert.True(Check(Slot(chair: Chair1, from: 11, to: 12), [Existing(chair: Chair1, from: 10, to: 11)]).IsOk);
        Assert.True(Check(Slot(chair: Chair1, from: 9, to: 10), [Existing(chair: Chair1, from: 10, to: 11)]).IsOk);
    }

    [Fact]
    public void CancelledAppointments_FreeTheSlot()
    {
        var cancelled = Existing(chair: Chair1);
        cancelled.Cancel("Viaje del paciente", DateTime.UtcNow);

        Assert.True(Check(Slot(chair: Chair1), [cancelled]).IsOk);
    }

    [Fact]
    public void Moving_DoesNotCollideWithItself()
    {
        var existing = Existing(chair: Chair1, dentist: DrReyes, patient: Luis);

        Assert.True(Check(Slot(chair: Chair1, from: 10, to: 12, id: existing.Id), [existing]).IsOk);
    }

    [Fact]
    public void NoChair_SkipsTheChairCheck()
        => Assert.True(Check(Slot() with { ChairId = null }, [Existing(chair: Chair1, dentist: DraMendez)]).IsOk);

    [Fact]
    public void ChairBlock_BlocksThatChairOnly()
    {
        var block = new BlockedSlot(Branch, Chair1, null, Local(12), Local(13), "Mantenimiento");

        Assert.Equal(SchedulingConflict.Blocked, Check(Slot(chair: Chair1, from: 12, to: 13), blocks: [block]).Conflict);
        Assert.True(Check(Slot(chair: Chair2, from: 12, to: 13), blocks: [block]).IsOk);
    }

    [Fact]
    public void DentistBlock_BlocksThatDentistOnAnyChair()
    {
        var block = new BlockedSlot(Branch, null, DrReyes, Local(8), Local(18), "Congreso");

        var check = Check(Slot(chair: Chair2, dentist: DrReyes), blocks: [block]);

        Assert.Equal(SchedulingConflict.Blocked, check.Conflict);
        Assert.Equal(block.Id, check.WithId);
        Assert.True(Check(Slot(dentist: DraMendez), blocks: [block]).IsOk);
    }

    [Fact]
    public void BranchBlock_BlocksEverything_OfThatBranchOnly()
    {
        var holiday = new BlockedSlot(Branch, null, null, Local(0), Local(19), "Feriado");

        Assert.Equal(SchedulingConflict.Blocked, Check(Slot(), blocks: [holiday]).Conflict);
        Assert.True(Check(Slot(branch: OtherBranch), blocks: [holiday]).IsOk);
    }

    [Fact]
    public void WorkingHours_AreCheckedInBranchTime()
    {
        DentistSchedule[] monday = [new(DrReyes, Branch, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)), new(DrReyes, Branch, DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0))];

        Assert.True(Check(Slot(from: 8, to: 9), schedules: monday).IsOk);
        Assert.True(Check(Slot(from: 11, to: 12), schedules: monday).IsOk);
        Assert.Equal(SchedulingConflict.OutsideWorkingHours, Check(Slot(from: 11, to: 13), schedules: monday).Conflict);
        Assert.Equal(SchedulingConflict.OutsideWorkingHours, Check(Slot(from: 12, to: 13), schedules: monday).Conflict);
        Assert.Equal(SchedulingConflict.OutsideWorkingHours, Check(Slot(from: 7, to: 8), schedules: monday).Conflict);
    }

    [Fact]
    public void WorkingHours_AtAnotherBranch_DoNotCount()
    {
        DentistSchedule[] elsewhere = [new(DrReyes, OtherBranch, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(18, 0))];

        Assert.Equal(SchedulingConflict.OutsideWorkingHours, Check(Slot(), schedules: elsewhere).Conflict);
    }

    [Fact]
    public void DentistWithoutAnySchedule_CanBeBookedAnyTime()
    {
        DentistSchedule[] onlyMendez = [new(DraMendez, Branch, DayOfWeek.Tuesday, new TimeOnly(8, 0), new TimeOnly(12, 0))];

        Assert.True(Check(Slot(dentist: DrReyes, from: 18, to: 19), schedules: onlyMendez).IsOk);
    }

    [Fact]
    public void Block_ComesBeforeBusy()
    {
        var block = new BlockedSlot(Branch, Chair1, null, Local(10), Local(11), "Mantenimiento");

        Assert.Equal(SchedulingConflict.Blocked, Check(Slot(chair: Chair1), [Existing(chair: Chair1)], [block]).Conflict);
    }

    [Fact]
    public void CoveredBy_ListsAppointmentsUnderANewBlock()
    {
        var underChair = Existing(chair: Chair1, from: 12, to: 13);
        var otherChair = Existing(chair: Chair2, from: 12, to: 13);
        var cancelled = Existing(chair: Chair1, from: 12, to: 13);
        cancelled.Cancel("No viene", DateTime.UtcNow);
        var block = new BlockedSlot(Branch, Chair1, null, Local(12), Local(14), "Mantenimiento");

        Assert.Equal([underChair], SchedulingRules.CoveredBy(block, [underChair, otherChair, cancelled]));
    }
}
