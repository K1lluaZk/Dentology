using Dentology.Application.Patients;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Core;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Patients;

public class MedicalRecordServiceTests
{
    private static readonly Guid DentistId = Guid.NewGuid();
    private readonly Patient _patient = new(1, "Camila", "Vargas");
    private readonly Mock<IPatientRepository> _patients = new();
    private readonly Mock<IMedicalRecordRepository> _records = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUserContext> _currentUser = new();
    private readonly TestTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero));
    private MedicalHistory? _current;
    private MedicalHistory? _addedHistory;
    private MedicalAlert? _addedAlert;

    public MedicalRecordServiceTests()
    {
        _patients.Setup(p => p.GetByIdAsync(_patient.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_patient);
        _records.Setup(r => r.GetCurrentHistoryAsync(_patient.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => _current);
        _records.Setup(r => r.AddHistoryAsync(It.IsAny<MedicalHistory>(), It.IsAny<CancellationToken>()))
            .Callback<MedicalHistory, CancellationToken>((history, _) =>
            {
                history.CreatedBy = DentistId.ToString();
                _addedHistory = history;
            });
        _records.Setup(r => r.AddAlertAsync(It.IsAny<MedicalAlert>(), It.IsAny<CancellationToken>()))
            .Callback<MedicalAlert, CancellationToken>((alert, _) => _addedAlert = alert);
        _users.Setup(u => u.GetNamesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [DentistId] = "Dr. Carlos Méndez" });
        _currentUser.Setup(c => c.UserId).Returns(DentistId);
    }

    [Fact]
    public async Task SaveHistory_FirstTime_CreatesVersionOne()
    {
        var dto = await CreateService().SaveHistoryAsync(_patient.Id, Request(baseVersion: 0));

        Assert.Equal(1, dto.Version);
        Assert.Equal("Warfarina 5 mg", dto.Medications);
        Assert.Equal("Dr. Carlos Méndez", dto.RecordedBy);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveHistory_Change_AddsTheNextVersion()
    {
        _current = MedicalHistory.Next(_patient.Id, null, new MedicalHistoryContent(null, "Ninguno", null, null, null, null, null));

        var dto = await CreateService().SaveHistoryAsync(_patient.Id, Request(baseVersion: 1));

        Assert.Equal(2, dto.Version);
        Assert.Equal(2, _addedHistory!.Version);
    }

    [Fact]
    public async Task SaveHistory_SameAnswers_AddsNothing()
    {
        _current = MedicalHistory.Next(_patient.Id, null, Content());

        var dto = await CreateService().SaveHistoryAsync(_patient.Id, Request(baseVersion: 1));

        Assert.Equal(1, dto.Version);
        _records.Verify(r => r.AddHistoryAsync(It.IsAny<MedicalHistory>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task SaveHistory_OnAnOldVersion_IsAConflict(int baseVersion)
    {
        _current = MedicalHistory.Next(_patient.Id, null, Content());

        var error = await Assert.ThrowsAsync<ConflictException>(() => CreateService().SaveHistoryAsync(_patient.Id, Request(baseVersion)));

        Assert.Equal(MedicalRecordErrorCodes.MedicalHistoryOutdated, error.Code);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UnknownPatient_IsNotFound()
    {
        var service = CreateService();
        var unknown = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetHistoryAsync(unknown));
        await Assert.ThrowsAsync<NotFoundException>(() => service.SaveHistoryAsync(unknown, Request(0)));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetAlertsAsync(unknown, false));
        await Assert.ThrowsAsync<NotFoundException>(() => service.AddAlertAsync(unknown, AlertRequest()));
    }

    [Fact]
    public async Task AddAlert_SavesIt()
    {
        var dto = await CreateService().AddAlertAsync(_patient.Id, AlertRequest());

        Assert.Equal("Alergia a la penicilina", dto.Description);
        Assert.Equal(AlertSeverities.Severe, dto.Severity);
        Assert.True(dto.IsActive);
        Assert.Equal(_patient.Id, _addedAlert!.PatientId);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("severe")]
    [InlineData("0")]
    [InlineData("Grave")]
    public async Task AddAlert_WithUnknownSeverity_IsRejected(string severity)
    {
        var request = AlertRequest();
        request.Severity = severity;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().AddAlertAsync(_patient.Id, request));

        Assert.Equal(MedicalRecordErrorCodes.InvalidAlertSeverity, error.Code);
    }

    [Fact]
    public async Task DeactivateAlert_RecordsWhoAndWhy()
    {
        var alert = new MedicalAlert(_patient.Id, "Anticoagulantes", AlertSeverity.Caution);
        _records.Setup(r => r.GetAlertAsync(_patient.Id, alert.Id, It.IsAny<CancellationToken>())).ReturnsAsync(alert);

        var dto = await CreateService().DeactivateAlertAsync(_patient.Id, alert.Id, new DeactivateMedicalAlertRequest { Reason = "Suspendió la warfarina" });

        Assert.False(dto.IsActive);
        Assert.Equal("Suspendió la warfarina", dto.DeactivationReason);
        Assert.Equal("Dr. Carlos Méndez", dto.DeactivatedBy);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, dto.DeactivatedAt);
    }

    [Fact]
    public async Task DeactivateAlert_AlreadyInactive_IsAConflict()
    {
        var alert = new MedicalAlert(_patient.Id, "Anticoagulantes", AlertSeverity.Caution);
        alert.Deactivate("Ya no aplica", null, _time.GetUtcNow().UtcDateTime);
        _records.Setup(r => r.GetAlertAsync(_patient.Id, alert.Id, It.IsAny<CancellationToken>())).ReturnsAsync(alert);

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            CreateService().DeactivateAlertAsync(_patient.Id, alert.Id, new DeactivateMedicalAlertRequest { Reason = "Otra vez" }));

        Assert.Equal(MedicalRecordErrorCodes.AlertAlreadyInactive, error.Code);
    }

    [Fact]
    public async Task DeactivateAlert_Unknown_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() =>
            CreateService().DeactivateAlertAsync(_patient.Id, Guid.NewGuid(), new DeactivateMedicalAlertRequest { Reason = "x" }));

    private static MedicalHistoryContent Content() =>
        new("Ninguna conocida", "Warfarina 5 mg", "Penicilina (urticaria)", null, false, "Bruxismo nocturno", null);

    private static SaveMedicalHistoryRequest Request(int baseVersion) => new()
    {
        BaseVersion = baseVersion,
        Diseases = "Ninguna conocida",
        Medications = "Warfarina 5 mg",
        Allergies = "Penicilina (urticaria)",
        IsPregnant = false,
        Habits = "Bruxismo nocturno",
    };

    private static CreateMedicalAlertRequest AlertRequest() => new() { Description = "Alergia a la penicilina", Severity = AlertSeverities.Severe };

    private MedicalRecordService CreateService()
        => new(_patients.Object, _records.Object, _users.Object, _unitOfWork.Object, _currentUser.Object, _time);
}
