using System.Text;
using Dentology.Application.Patients;
using Dentology.Application.Tests.Import;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Import;
using Moq;

namespace Dentology.Application.Tests.Patients;

public class PatientImportServiceTests
{
    private readonly Mock<IPatientRepository> _patients = new();
    private readonly Mock<IRepository<InsuranceProvider>> _providers = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly TestTimeProvider _time = new(new DateTimeOffset(2026, 12, 13, 15, 0, 0, TimeSpan.Zero));
    private readonly List<Patient> _added = [];
    private readonly InsuranceProvider _humano = new("ARS Humano");
    private readonly List<PatientKey> _existing = [];

    public PatientImportServiceTests()
    {
        _patients.Setup(p => p.NextRecordNumberAsync(It.IsAny<CancellationToken>())).ReturnsAsync(41);
        _patients.Setup(p => p.GetKeysAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _existing);
        _patients.Setup(p => p.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((patient, _) => _added.Add(patient));
        _providers.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([_humano, new InsuranceProvider("Senasa")]);
    }

    private PatientImportService Service() => new(new TabularFileReader(), _patients.Object, _providers.Object, _unitOfWork.Object, _time);

    private static MemoryStream Csv(params string[] lines) => new(Encoding.UTF8.GetBytes(string.Join('\n', lines)));

    private Task<PatientImportPreviewDto> PreviewAsync(params string[] lines) => Service().PreviewAsync(Csv(lines), "pacientes.csv");

    [Fact]
    public async Task SpanishHeaders_AreRecognized_AndUnknownOnesIgnored()
    {
        var preview = await PreviewAsync("Nombre;Apellidos;Cédula;Fecha de Nacimiento;Sexo;Teléfono;Correo;ARS;No. Póliza;Notas", "Camila;Vargas;402-2345678-1;14/03/1992;F;809-555-0101;camila@correo.do;ARS HUMANO;123;algo");

        Assert.Equal(
            [PatientImportFields.FirstName, PatientImportFields.LastName, PatientImportFields.NationalId, PatientImportFields.BirthDate, PatientImportFields.Sex,
             PatientImportFields.Phone, PatientImportFields.Email, PatientImportFields.Insurance, PatientImportFields.PolicyNumber, null],
            preview.Columns.Select(c => c.Field));
        var row = Assert.Single(preview.Rows);
        Assert.Equal((ImportRowStatus.Ready, 2, "Camila Vargas", new DateOnly(1992, 3, 14)), (row.Status, row.Line, row.FullName, row.BirthDate));
        Assert.Equal((1, 0, 0), (preview.ReadyCount, preview.ErrorCount, preview.DuplicateCount));
    }

    [Fact]
    public async Task AFullNameColumn_IsSplitAtTheFirstWord()
    {
        var preview = await PreviewAsync("Paciente,Celular", "María José Núñez Peña,8095550101", "Pedro,8095550102");

        Assert.Equal("María José Núñez Peña", preview.Rows[0].FullName);
        Assert.Equal(ImportRowStatus.Ready, preview.Rows[0].Status);
        Assert.Equal([ImportRowErrors.MissingName], preview.Rows[1].Errors);
    }

    [Theory]
    [InlineData("Ana;Gil;123;;;8095550101;;", PatientErrorCodes.InvalidNationalId)]
    [InlineData("Ana;Gil;;;;555;;", PatientErrorCodes.InvalidPhone)]
    [InlineData("Ana;Gil;;;;;;", PatientErrorCodes.InvalidPhone)]
    [InlineData("Ana;Gil;;31/02/1990;;8095550101;;", PatientErrorCodes.InvalidBirthDate)]
    [InlineData("Ana;Gil;;01/01/2030;;8095550101;;", PatientErrorCodes.InvalidBirthDate)]
    [InlineData("Ana;Gil;;;X;8095550101;;", PatientErrorCodes.InvalidSex)]
    [InlineData("Ana;Gil;;;;8095550101;no-es-correo;", ImportRowErrors.InvalidEmail)]
    [InlineData("Ana;Gil;;;;8095550101;;Mapfre", ImportRowErrors.UnknownInsurance)]
    public async Task ARowBreakingARule_IsAnError(string line, string code)
    {
        var preview = await PreviewAsync("Nombre;Apellido;Cedula;Nacimiento;Sexo;Telefono;Email;Seguro", line);

        var row = Assert.Single(preview.Rows);
        Assert.Equal(ImportRowStatus.Error, row.Status);
        Assert.Contains(code, row.Errors);
    }

    [Fact]
    public async Task ARowWithSeveralProblems_ShowsThemAll()
    {
        var preview = await PreviewAsync("Nombre;Apellido;Nacimiento;Telefono;Email", "Juan;Pérez;31/02/1990;555;no-es-correo");

        Assert.Equal(
            [PatientErrorCodes.InvalidBirthDate, ImportRowErrors.InvalidEmail, PatientErrorCodes.InvalidPhone],
            Assert.Single(preview.Rows).Errors);
    }

    [Theory]
    [InlineData("Privado")]
    [InlineData("N/A")]
    [InlineData("")]
    public async Task NoInsurance_IsPrivate(string insurance)
    {
        var preview = await PreviewAsync("Nombre;Apellido;Telefono;ARS", $"Ana;Gil;8095550101;{insurance}");

        Assert.Equal(ImportRowStatus.Ready, Assert.Single(preview.Rows).Status);
    }

    [Fact]
    public async Task ExistingPatients_AreDuplicates_ByCedula_OrByNameAndPhone()
    {
        _existing.Add(new PatientKey(7, "40223456781", "OTRO NOMBRE", "8095550199"));
        _existing.Add(new PatientKey(9, null, "LUIS PENA", "8295550102"));

        var preview = await PreviewAsync(
            "Nombre;Apellido;Cedula;Telefono",
            "Camila;Vargas;402-2345678-1;8095550101",
            "luis;peña;;829-555-0102",
            "Luis;Peña;;8295550199");

        Assert.Equal([ImportRowStatus.Duplicate, ImportRowStatus.Duplicate, ImportRowStatus.Ready], preview.Rows.Select(r => r.Status));
        Assert.Equal(["HC-0007", "HC-0009", null], preview.Rows.Select(r => r.ExistingRecordNumber));
    }

    [Fact]
    public async Task TheSamePatientTwiceInTheFile_OnlyTheFirstIsImported()
    {
        var preview = await PreviewAsync(
            "Nombre;Apellido;Cedula;Telefono",
            "Camila;Vargas;402-2345678-1;8095550101",
            "Camila M.;Vargas;40223456781;8095550111",
            "Ana;Gil;;8095550102",
            "ANA;GIL;;809-555-0102");

        Assert.Equal([ImportRowStatus.Ready, ImportRowStatus.Error, ImportRowStatus.Ready, ImportRowStatus.Error], preview.Rows.Select(r => r.Status));
        Assert.Equal([ImportRowErrors.DuplicateInFile], preview.Rows[1].Errors);
    }

    [Fact]
    public async Task ACedulaThatExcelTurnedIntoANumber_GetsItsZerosBack()
    {
        var bytes = MinimalXlsx.Create([["Nombre", "Apellido", "Cédula", "Teléfono"], ["Ana", "Gil", 1234567890L, 8095550101L]]);

        var preview = await Service().PreviewAsync(new MemoryStream(bytes), "pacientes.xlsx");

        var row = Assert.Single(preview.Rows);
        Assert.Equal((ImportRowStatus.Ready, "01234567890"), (row.Status, row.NationalId));
    }

    [Fact]
    public async Task Preview_ChangesNothing()
    {
        await PreviewAsync("Nombre;Apellido;Telefono", "Ana;Gil;8095550101");

        Assert.Empty(_added);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Import_CreatesTheReadyRows_WithConsecutiveRecordNumbers_InOneCommit()
    {
        _existing.Add(new PatientKey(3, "40223456781", "CAMILA VARGAS", "8095550101"));
        var csv = Csv(
            "Nombre;Apellido;Cedula;Nacimiento;Sexo;Telefono;ARS;Poliza",
            "Camila;Vargas;402-2345678-1;;;8095550101;;",
            "Ana;Gil;001-1234567-8;1990-05-02;Femenino;8095550102;ars humano;P-55",
            "Sin;Telefono;;;;;;",
            "Luis;Peña;;;M;8295550103;Privado;");

        var result = await Service().ImportAsync(csv, "pacientes.csv");

        Assert.Equal((2, 2, "HC-0041", "HC-0042"), (result.Created, result.Skipped, result.FirstRecordNumber, result.LastRecordNumber));
        Assert.Equal(["Ana Gil", "Luis Peña"], _added.Select(p => p.FullName));
        Assert.Equal([41, 42], _added.Select(p => p.RecordNumber));
        var ana = _added[0];
        Assert.Equal(("00112345678", new DateOnly(1990, 5, 2), Sex.Female, "8095550102"), (ana.NationalId, ana.BirthDate, ana.Sex, ana.Phone));
        Assert.Equal((_humano.Id, "P-55"), (ana.CurrentInsurance!.InsuranceProviderId, ana.CurrentInsurance.PolicyNumber));
        Assert.Null(_added[1].CurrentInsurance);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Import_WithNothingReady_CommitsNothing()
    {
        var result = await Service().ImportAsync(Csv("Nombre;Apellido;Telefono", "Ana;Gil;555"), "p.csv");

        Assert.Equal((0, 1), (result.Created, result.Skipped));
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Nombre;Apellido\nAna;Gil", PatientImportErrorCodes.MissingColumns)]
    [InlineData("Nombre;Telefono\nAna;8095550101", PatientImportErrorCodes.MissingColumns)]
    [InlineData("Nombre;Apellido;Telefono\n", PatientImportErrorCodes.EmptyFile)]
    public async Task AFileWithoutTheNeededColumns_IsRefused(string csv, string code)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().PreviewAsync(Csv(csv), "p.csv"));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task AnUnsupportedFile_IsRefusedWithItsCode()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().PreviewAsync(Csv("x"), "p.docx"));

        Assert.Equal(PatientImportErrorCodes.UnsupportedFile, error.Code);
    }
}
