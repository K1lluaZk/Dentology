using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Identity;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.API.IntegrationTests;

public sealed class PatientEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private HttpClient _reception = null!;

    public async Task InitializeAsync()
    {
        await TestData.SeedAsync(_factory);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _reception.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Create_ReturnsTheNewPatient_WithRecordNumber()
    {
        var response = await _reception.PostAsJsonAsync("/api/patients", Patient("Camila", "Vargas", "402-2345678-1", "809-555-0118"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var patient = await response.Content.ReadFromJsonAsync<PatientDto>();
        Assert.Equal("HC-0001", patient!.RecordNumber);
        Assert.Equal("402-2345678-1", patient.NationalId);
        Assert.Equal(response.Headers.Location!.AbsolutePath, $"/api/patients/{patient.Id}");

        var second = await CreateAsync("Luis", "Ramírez", null, "8095550190");
        Assert.Equal("HC-0002", second.RecordNumber);
    }

    [Fact]
    public async Task Create_WithTakenCedula_Is409_AndPointsAtTheExistingPatient()
    {
        var existing = await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");

        var response = await _reception.PostAsJsonAsync("/api/patients", Patient("Otra", "Persona", "402-2345678-1", "8295550000"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(PatientErrorCodes.NationalIdTaken, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(existing.Id, problem.RootElement.GetProperty("existingPatientId").GetGuid());
        Assert.Equal("HC-0001", problem.RootElement.GetProperty("existingRecordNumber").GetString());
    }

    [Fact]
    public async Task SameCedula_IsAllowedInAnotherClinic()
    {
        await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");
        using var clinicB = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist, "b");

        var response = await clinicB.PostAsJsonAsync("/api/patients", Patient("Camila", "Vargas", "40223456781", "8095550118"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Update_CannotTakeAnotherPatientsCedula()
    {
        await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");
        var other = await CreateAsync("Luis", "Ramírez", "00176543210", "8095550190");

        var response = await _reception.PutAsJsonAsync($"/api/patients/{other.Id}", Patient("Luis", "Ramírez", "40223456781", "8095550190"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("camila", "Camila Vargas")]
    [InlineData("VARGAS cam", "Camila Vargas")]
    [InlineData("ramirez", "Luis Ramírez")]
    [InlineData("Ramírez", "Luis Ramírez")]
    [InlineData("402-2345", "Camila Vargas")]
    [InlineData("40223456781", "Camila Vargas")]
    [InlineData("809-555-0190", "Luis Ramírez")]
    [InlineData("0190", "Luis Ramírez")]
    public async Task Search_FindsByNameCedulaOrPhone(string text, string expectedName)
    {
        await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");
        await CreateAsync("Luis", "Ramírez", "00176543210", "8095550190");

        var result = await SearchAsync($"search={Uri.EscapeDataString(text)}");

        var patient = Assert.Single(result.Items);
        Assert.Equal(expectedName, patient.FullName);
    }

    [Fact]
    public async Task Search_WithTooFewDigits_FindsNothing()
    {
        await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");

        Assert.Empty((await SearchAsync("search=40")).Items);
    }

    [Fact]
    public async Task Search_PagesAndOrdersByName()
    {
        foreach (var name in new[] { "Elena", "Bruno", "Daniel", "Alicia", "Carla" })
        {
            await CreateAsync(name, "Prueba", null, "8095550100");
        }

        var page2 = await SearchAsync("page=2&pageSize=2");

        Assert.Equal(5, page2.Total);
        Assert.Equal(3, page2.PageCount);
        Assert.Equal(["Carla Prueba", "Daniel Prueba"], page2.Items.Select(p => p.FullName));
    }

    [Fact]
    public async Task Insurance_IsShownFilteredAndKeptAsHistory()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        var arsA = await (await admin.PostAsJsonAsync("/api/insurance-providers", new SaveInsuranceProviderRequest { Name = "ARS Uno" }))
            .Content.ReadFromJsonAsync<InsuranceProviderDto>();
        var arsB = await (await admin.PostAsJsonAsync("/api/insurance-providers", new SaveInsuranceProviderRequest { Name = "ARS Dos" }))
            .Content.ReadFromJsonAsync<InsuranceProviderDto>();

        var request = Patient("Camila", "Vargas", null, "8095550118");
        request.InsuranceProviderId = arsA!.Id;
        request.PolicyNumber = "POL-1";
        var camila = await (await _reception.PostAsJsonAsync("/api/patients", request)).Content.ReadFromJsonAsync<PatientDto>();
        await CreateAsync("Luis", "Ramírez", null, "8095550190");

        Assert.Equal("ARS Uno", camila!.Insurance!.InsuranceName);
        Assert.Equal(["Camila Vargas"], (await SearchAsync($"insuranceProviderId={arsA.Id}")).Items.Select(p => p.FullName));
        Assert.Equal(["Luis Ramírez"], (await SearchAsync("withoutInsurance=true")).Items.Select(p => p.FullName));

        request.InsuranceProviderId = arsB!.Id;
        request.PolicyNumber = "POL-2";
        var updated = await (await _reception.PutAsJsonAsync($"/api/patients/{camila.Id}", request)).Content.ReadFromJsonAsync<PatientDto>();

        Assert.Equal("ARS Dos", updated!.Insurance!.InsuranceName);
        using var scope = _factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<DentologyDbContext>().PatientInsurances
            .IgnoreQueryFilters().Where(i => i.PatientId == camila.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, r => r.EndedAt is null);
    }

    [Fact]
    public async Task InsurerOfAnotherClinic_CannotBeAssigned()
    {
        using var adminB = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");
        var arsOfB = await (await adminB.PostAsJsonAsync("/api/insurance-providers", new SaveInsuranceProviderRequest { Name = "ARS de B" }))
            .Content.ReadFromJsonAsync<InsuranceProviderDto>();
        var request = Patient("Camila", "Vargas", null, "8095550118");
        request.InsuranceProviderId = arsOfB!.Id;

        var response = await _reception.PostAsJsonAsync("/api/patients", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PatientOfAnotherClinic_Is404_AndNotListed()
    {
        var camila = await CreateAsync("Camila", "Vargas", "40223456781", "8095550118");
        using var clinicB = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");

        var get = await clinicB.GetAsync($"/api/patients/{camila.Id}");
        var put = await clinicB.PutAsJsonAsync($"/api/patients/{camila.Id}", Patient("X", "Y", null, "8095550000"));
        var list = await clinicB.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients?search=camila");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Empty(list!.Items);
    }

    [Fact]
    public async Task Assistant_CanRead_ButNotRegister()
    {
        var camila = await CreateAsync("Camila", "Vargas", null, "8095550118");
        using var assistant = await TestData.SignedInClientAsync(_factory, UserRole.Assistant);

        Assert.Equal(HttpStatusCode.OK, (await assistant.GetAsync($"/api/patients/{camila.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await assistant.PostAsJsonAsync("/api/patients", Patient("A", "B", null, "8095550000"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await assistant.PutAsJsonAsync($"/api/patients/{camila.Id}", Patient("A", "B", null, "8095550000"))).StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Admin)]
    public async Task DentistAndAdmin_CanRegister(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var response = await client.PostAsJsonAsync("/api/patients", Patient("Nuevo", "Paciente", null, "8095550000"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task OnlyAdmin_ManagesInsurers()
    {
        var response = await _reception.PostAsJsonAsync("/api/insurance-providers", new SaveInsuranceProviderRequest { Name = "ARS X" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _reception.GetAsync("/api/insurance-providers")).StatusCode);
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/patients")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/insurance-providers")).StatusCode);
    }

    [Fact]
    public async Task InvalidPhone_Is400WithCode()
    {
        var response = await _reception.PostAsJsonAsync("/api/patients", Patient("A", "B", null, "555"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(PatientErrorCodes.InvalidPhone, problem.RootElement.GetProperty("code").GetString());
    }

    private static SavePatientRequest Patient(string firstName, string lastName, string? nationalId, string phone) => new()
    {
        FirstName = firstName,
        LastName = lastName,
        NationalId = nationalId,
        Phone = phone,
    };

    private async Task<PatientDto> CreateAsync(string firstName, string lastName, string? nationalId, string phone)
    {
        var response = await _reception.PostAsJsonAsync("/api/patients", Patient(firstName, lastName, nationalId, phone));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PatientDto>())!;
    }

    private async Task<PagedResult<PatientListItemDto>> SearchAsync(string query)
        => (await _reception.GetFromJsonAsync<PagedResult<PatientListItemDto>>($"/api/patients?{query}"))!;
}
