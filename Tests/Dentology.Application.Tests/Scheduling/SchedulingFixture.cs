using Dentology.Application.Scheduling;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Moq;

namespace Dentology.Application.Tests.Scheduling;

/// <summary>
/// In-memory clinic for the scheduling services: one branch (Santo Domingo, UTC-4), two chairs, two
/// dentists, a receptionist, two patients. "Now" is Saturday 2026-12-12 11:00 local.
/// </summary>
internal sealed class SchedulingFixture
{
    public static readonly DateOnly Monday = new(2026, 12, 14);

    public SchedulingFixture()
    {
        Scheduling.Setup(s => s.GetChairsAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? branchId, CancellationToken _) => [.. Chairs.Where(c => branchId is null || c.BranchId == branchId)]);
        Scheduling.Setup(s => s.GetChairAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Chairs.FirstOrDefault(c => c.Id == id));
        Scheduling.Setup(s => s.GetSchedulesAsync(It.IsAny<IReadOnlyCollection<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid>? ids, CancellationToken _) => [.. Schedules.Where(s => ids is null || ids.Contains(s.DentistId))]);
        Scheduling.Setup(s => s.GetBlocksAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid branchId, DateTime from, DateTime to, CancellationToken _) =>
                [.. Blocks.Where(b => b.BranchId == branchId && b.StartsAt < to && from < b.EndsAt)]);
        Scheduling.Setup(s => s.GetBlockAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Blocks.FirstOrDefault(b => b.Id == id));
        Scheduling.Setup(s => s.AddBlockAsync(It.IsAny<BlockedSlot>(), It.IsAny<CancellationToken>()))
            .Callback<BlockedSlot, CancellationToken>((block, _) => Blocks.Add(block));
        Scheduling.Setup(s => s.GetAppointmentsAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid branchId, DateTime from, DateTime to, CancellationToken _) =>
                [.. Appointments.Where(a => a.BranchId == branchId && a.StartsAt < to && from < a.EndsAt)]);
        Scheduling.Setup(s => s.GetPossibleConflictsAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid branchId, Guid? dentistId, Guid patientId, DateTime from, DateTime to, CancellationToken _) =>
                [.. Appointments.Where(a => (a.BranchId == branchId || (dentistId != null && a.DentistId == dentistId) || a.PatientId == patientId)
                    && a.Status.HoldsTime() && a.StartsAt < to && from < a.EndsAt)]);
        Scheduling.Setup(s => s.GetAppointmentAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Appointments.FirstOrDefault(a => a.Id == id));
        Scheduling.Setup(s => s.AddAppointmentAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()))
            .Callback<Appointment, CancellationToken>((appointment, _) => Appointments.Add(appointment));
        Scheduling.Setup(s => s.NextAppointmentNumberAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => Appointments.Count + 1);
        Scheduling.Setup(s => s.AddStatusHistoryAsync(It.IsAny<AppointmentStatusHistory>(), It.IsAny<CancellationToken>()))
            .Callback<AppointmentStatusHistory, CancellationToken>((history, _) => History.Add(history));
        Scheduling.Setup(s => s.GetStatusHistoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => [.. History.Where(h => h.AppointmentId == id).OrderBy(h => h.ChangedAt)]);
        Notifier.Setup(n => n.BranchChangedAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, DateOnly, Guid?, CancellationToken>((branchId, date, appointmentId, _) => Notifications.Add((branchId, date, appointmentId)))
            .Returns(Task.CompletedTask);

        Branches.Setup(b => b.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == Branch.Id ? Branch : null);
        Branches.Setup(b => b.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Branch]);

        IReadOnlyList<User> users = [Dentist, OtherDentist, Receptionist];
        Users.Setup(u => u.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => users.FirstOrDefault(u => u.Id == id));
        Users.Setup(u => u.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(users);
        Users.Setup(u => u.GetNamesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(users.ToDictionary(u => u.Id, u => u.FullName));

        IReadOnlyList<Patient> patients = [Camila, Luis];
        Patients.Setup(p => p.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => patients.FirstOrDefault(p => p.Id == id));
        Patients.Setup(p => p.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => [.. patients.Where(p => ids.Contains(p.Id))]);
        MedicalRecords.Setup(m => m.CountActiveAlertsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int> { [Camila.Id] = 2 });

        SignInAs(Receptionist);
        Chairs = [new Chair(Branch.Id, "Sillón 01", 1), new Chair(Branch.Id, "Sillón 02", 2)];
    }

    public Branch Branch { get; } = new("Sede Central");

    public List<Chair> Chairs { get; }

    public User Dentist { get; } = new("dentista@clinica.do", "Dr. Carlos Méndez", UserRole.Dentist);

    public User OtherDentist { get; } = new("ana@clinica.do", "Dra. Ana Gómez", UserRole.Dentist);

    public User Receptionist { get; } = new("recepcion@clinica.do", "Laura Peña", UserRole.Receptionist);

    public Patient Camila { get; } = new(1, "Camila", "Vargas");

    public Patient Luis { get; } = new(2, "Luis", "Ramírez");

    public List<DentistSchedule> Schedules { get; } = [];

    public List<BlockedSlot> Blocks { get; } = [];

    public List<Appointment> Appointments { get; } = [];

    public List<AppointmentStatusHistory> History { get; } = [];

    public List<(Guid BranchId, DateOnly Date, Guid? AppointmentId)> Notifications { get; } = [];

    public Mock<IScheduleNotifier> Notifier { get; } = new();

    public Mock<ISchedulingRepository> Scheduling { get; } = new();

    public Mock<IRepository<Branch>> Branches { get; } = new();

    public Mock<IUserRepository> Users { get; } = new();

    public Mock<IPatientRepository> Patients { get; } = new();

    public Mock<IMedicalRecordRepository> MedicalRecords { get; } = new();

    public Mock<IUnitOfWork> UnitOfWork { get; } = new();

    public Mock<ICurrentUserContext> CurrentUser { get; } = new();

    public TestTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 12, 15, 0, 0, TimeSpan.Zero));

    /// <summary>Monday 2026-12-14 at the local hour, in UTC.</summary>
    public static DateTime Utc(int hour, int minute = 0) => new(2026, 12, 14, hour + 4, minute, 0, DateTimeKind.Utc);

    /// <summary>Monday 2026-12-14 at the local hour, as the client sends it.</summary>
    public static DateTime Local(int hour, int minute = 0) => new(2026, 12, 14, hour, minute, 0, DateTimeKind.Unspecified);

    public void SignInAs(User user) => CurrentUser.Setup(c => c.UserId).Returns(user.Id);

    /// <summary>Saturday 2026-12-12 (today) at the local hour, in UTC.</summary>
    public static DateTime TodayUtc(int hour, int minute = 0) => new(2026, 12, 12, hour + 4, minute, 0, DateTimeKind.Utc);

    public Appointment Book(Guid patientId, User dentist, Chair? chair, int hour, int hours = 1, bool today = false)
    {
        var start = today ? TodayUtc(hour) : Utc(hour);
        var appointment = new Appointment(Appointments.Count + 1, patientId, Branch.Id, dentist.Id, chair?.Id, start, start.AddHours(hours), "Limpieza");
        Appointments.Add(appointment);
        return appointment;
    }

    public SchedulingLookup Lookup() => new(Branches.Object, Users.Object, Patients.Object, MedicalRecords.Object, Scheduling.Object, CurrentUser.Object);

    public AppointmentService AppointmentService() => new(Scheduling.Object, Patients.Object, Lookup(), UnitOfWork.Object, Notifier.Object, Time);

    public AppointmentLifecycleService Lifecycle()
        => new(Scheduling.Object, Users.Object, Lookup(), UnitOfWork.Object, Notifier.Object, Time);

    public AgendaService Agenda()
        => new(Branches.Object, Users.Object, Scheduling.Object, Lookup(), UnitOfWork.Object, CurrentUser.Object, Notifier.Object, Time);

    public ScheduleSetupService Setup() => new(Branches.Object, Users.Object, Scheduling.Object, UnitOfWork.Object);

    public void VerifySaved(Times times) => UnitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), times);
}
