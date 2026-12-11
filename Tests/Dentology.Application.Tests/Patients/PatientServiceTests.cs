using Dentology.Application.Patients;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Patients;

public class PatientServiceTests
{
    private readonly Mock<IPatientRepository> _patients = new();
    private readonly Mock<IRepository<InsuranceProvider>> _providers = new();
    private readonly Mock<IMedicalRecordRepository> _medicalRecords = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly TestTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero));
    private Patient? _added;

    public PatientServiceTests()
    {
        _patients.Setup(p => p.NextRecordNumberAsync(It.IsAny<CancellationToken>())).ReturnsAsync(185);
        _patients.Setup(p => p.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((patient, _) => _added = patient);
        _patients.Setup(p => p.GetWithInsuranceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _added?.Id == id ? _added : null);
        _medicalRecords.Setup(r => r.CountActiveAlertsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int>());
    }

    [Fact]
    public async Task Create_AssignsTheNextRecordNumber_AndFormatsTheResult()
    {
        var dto = await CreateService().CreateAsync(Request());

        Assert.Equal("HC-0185", dto.RecordNumber);
        Assert.Equal("402-2345678-1", dto.NationalId);
        Assert.Equal("809-555-0118", dto.Phone);
        Assert.Equal(34, dto.Age);
        Assert.Null(dto.Insurance);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_WithTakenCedula_PointsAtTheExistingPatient()
    {
        var existing = new Patient(12, "Otra", "Persona");
        _patients.Setup(p => p.FindByNationalIdAsync("40223456781", null, It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        var error = await Assert.ThrowsAsync<NationalIdTakenException>(() => CreateService().CreateAsync(Request()));

        Assert.Equal(PatientErrorCodes.NationalIdTaken, error.Code);
        Assert.Equal(existing.Id, error.Extensions["existingPatientId"]);
        Assert.Equal("HC-0012", error.Extensions["existingRecordNumber"]);
        _patients.Verify(p => p.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("NationalId", "123", PatientErrorCodes.InvalidNationalId)]
    [InlineData("Phone", "555", PatientErrorCodes.InvalidPhone)]
    [InlineData("Phone", "", PatientErrorCodes.InvalidPhone)]
    [InlineData("Sex", "female", PatientErrorCodes.InvalidSex)]
    [InlineData("EmergencyContactName", "Rosa", PatientErrorCodes.IncompleteEmergencyContact)]
    public async Task Create_WithInvalidField_ReturnsItsCode(string field, string value, string code)
    {
        var request = Request();
        typeof(SavePatientRequest).GetProperty(field)!.SetValue(request, value);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Create_WithFutureBirthDate_IsRejected()
    {
        var request = Request();
        request.BirthDate = new DateOnly(2027, 1, 1);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(PatientErrorCodes.InvalidBirthDate, error.Code);
    }

    [Fact]
    public async Task Create_WithInactiveInsurer_IsRejected()
    {
        var provider = new InsuranceProvider("ARS Cerrada");
        provider.Update("ARS Cerrada", isActive: false);
        _providers.Setup(p => p.GetByIdAsync(provider.Id, It.IsAny<CancellationToken>())).ReturnsAsync(provider);
        var request = Request();
        request.InsuranceProviderId = provider.Id;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(PatientErrorCodes.InvalidInsuranceProvider, error.Code);
    }

    [Fact]
    public async Task Update_UnknownPatient_IsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().UpdateAsync(Guid.NewGuid(), Request()));
    }

    [Fact]
    public async Task Update_KeepsAnInsurerThatWasDeactivatedLater()
    {
        var provider = new InsuranceProvider("ARS Vieja");
        _providers.Setup(p => p.GetByIdAsync(provider.Id, It.IsAny<CancellationToken>())).ReturnsAsync(provider);
        var request = Request();
        request.InsuranceProviderId = provider.Id;
        var created = await CreateService().CreateAsync(request);
        provider.Update("ARS Vieja", isActive: false);

        request.FirstName = "Camila Andrea";
        var updated = await CreateService().UpdateAsync(created.Id, request);

        Assert.Equal("Camila Andrea Vargas", updated.FullName);
    }

    [Theory]
    [InlineData(0, 0, 1, PatientService.DefaultPageSize)]
    [InlineData(3, 500, 3, PatientService.MaxPageSize)]
    public async Task Search_ClampsPaging(int page, int pageSize, int expectedPage, int expectedSize)
    {
        _patients.Setup(p => p.SearchAsync(It.IsAny<PatientSearch>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(([], 0));

        var result = await CreateService().SearchAsync(null, null, false, page, pageSize);

        Assert.Equal(expectedPage, result.Page);
        Assert.Equal(expectedSize, result.PageSize);
    }

    [Fact]
    public async Task Search_PassesTheAlertsFilter_AndCountsActiveAlerts()
    {
        var withAlerts = new Patient(1, "Camila", "Vargas");
        var without = new Patient(2, "Luis", "Ramírez");
        PatientSearch? sent = null;
        _patients.Setup(p => p.SearchAsync(It.IsAny<PatientSearch>(), It.IsAny<CancellationToken>()))
            .Callback<PatientSearch, CancellationToken>((search, _) => sent = search)
            .ReturnsAsync(([withAlerts, without], 2));
        _medicalRecords.Setup(r => r.CountActiveAlertsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int> { [withAlerts.Id] = 2 });

        var result = await CreateService().SearchAsync(null, null, false, 1, 20, withMedicalAlerts: true);

        Assert.True(sent!.WithMedicalAlerts);
        Assert.Equal(2, result.Items[0].ActiveAlertCount);
        Assert.Equal(0, result.Items[1].ActiveAlertCount);
    }

    private static SavePatientRequest Request() => new()
    {
        FirstName = "Camila",
        LastName = "Vargas",
        NationalId = "402-2345678-1",
        BirthDate = new DateOnly(1992, 3, 14),
        Sex = "Female",
        Phone = "809-555-0118",
    };

    private PatientService CreateService() => new(_patients.Object, _providers.Object, _medicalRecords.Object, _unitOfWork.Object, _time);
}
