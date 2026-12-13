using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>Sprint 8: the clinic's old patient list (CSV) imported by the Admin, checked first, never twice.</summary>
public sealed class PatientImportEndpointsTests : IAsyncLifetime, IDisposable
{
    private const string File = """
        Nombre;Apellidos;Cédula;Fecha de nacimiento;Sexo;Teléfono;ARS
        Camila;Vargas;402-2345678-1;14/03/1992;F;809-555-0101;Privado
        Luis;Peña;;02/05/1980;M;829-555-0102;
        Sin;Teléfono;;;;;
        """;

    private readonly DentologyApiFactory _factory = new();
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _factory.Dispose();
    }

    private static MultipartFormDataContent Upload(string text, string fileName = "pacientes.csv") => Upload(Encoding.UTF8.GetBytes(text), fileName);

    private static MultipartFormDataContent Upload(byte[] bytes, string fileName)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    [Fact]
    public async Task Preview_SaysWhatWillHappen_AndCreatesNothing()
    {
        var response = await _admin.PostAsync("/api/patients/import/preview", Upload(File));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = (await response.Content.ReadFromJsonAsync<PatientImportPreviewDto>())!;
        Assert.Equal(("pacientes.csv", 2, 1, 0), (preview.FileName, preview.ReadyCount, preview.ErrorCount, preview.DuplicateCount));
        Assert.Equal([PatientErrorCodes.InvalidPhone], preview.Rows[2].Errors);
        Assert.Equal(0, (await _admin.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients"))!.Total);
    }

    [Fact]
    public async Task Import_CreatesThePatients_AndASecondImportFindsThemAll()
    {
        var response = await _admin.PostAsync("/api/patients/import", Upload(File));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<PatientImportResultDto>())!;
        Assert.Equal((2, 1, "HC-0001", "HC-0002"), (result.Created, result.Skipped, result.FirstRecordNumber, result.LastRecordNumber));
        var patients = (await _admin.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients?search=Pena"))!;
        Assert.Equal("Luis Peña", Assert.Single(patients.Items).FullName);

        var again = (await (await _admin.PostAsync("/api/patients/import/preview", Upload(File))).Content.ReadFromJsonAsync<PatientImportPreviewDto>())!;
        Assert.Equal((0, 2), (again.ReadyCount, again.DuplicateCount));
        Assert.Equal(["HC-0001", "HC-0002"], again.Rows.Take(2).Select(r => r.ExistingRecordNumber));
        var second = (await (await _admin.PostAsync("/api/patients/import", Upload(File))).Content.ReadFromJsonAsync<PatientImportResultDto>())!;
        Assert.Equal(0, second.Created);
    }

    [Fact]
    public async Task AnotherClinic_DoesNotSeeTheImportedPatients_NorCountsThemAsDuplicates()
    {
        await _admin.PostAsync("/api/patients/import", Upload(File));
        using var otherAdmin = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");

        var preview = (await (await otherAdmin.PostAsync("/api/patients/import/preview", Upload(File))).Content.ReadFromJsonAsync<PatientImportPreviewDto>())!;

        Assert.Equal((2, 0), (preview.ReadyCount, preview.DuplicateCount));
        Assert.Equal(0, (await otherAdmin.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients"))!.Total);
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Assistant)]
    public async Task OnlyTheAdmin_Imports(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/patients/import/preview", Upload(File))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/patients/import", Upload(File))).StatusCode);
    }

    [Theory]
    [InlineData("/api/patients/import/preview")]
    [InlineData("/api/patients/import")]
    public async Task Anonymous_Gets401(string url)
    {
        using var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(url, Upload(File))).StatusCode);
    }

    [Fact]
    public async Task AnUnsupportedFile_IsRefused()
    {
        var response = await _admin.PostAsync("/api/patients/import/preview", Upload(File, "pacientes.pdf"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PatientImportErrorCodes.UnsupportedFile, await CodeAsync(response));
    }

    [Fact]
    public async Task AFileWithoutPhones_IsRefused()
    {
        var response = await _admin.PostAsync("/api/patients/import/preview", Upload("Nombre;Apellido\nAna;Gil"));

        Assert.Equal(PatientImportErrorCodes.MissingColumns, await CodeAsync(response));
    }

    [Fact]
    public async Task AFileOver5MB_IsRefused()
    {
        var big = new byte[(int)PatientImportLimits.MaxFileBytes + 1];

        var response = await _admin.PostAsync("/api/patients/import/preview", Upload(big, "pacientes.csv"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PatientImportErrorCodes.FileTooLarge, await CodeAsync(response));
    }

    [Fact]
    public async Task NoFile_IsABadRequest()
    {
        var response = await _admin.PostAsync("/api/patients/import/preview", new MultipartFormDataContent());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
