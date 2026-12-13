using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>Sprints 10–11: the odontogram is versioned, read by clinical roles and charted by dentists only.</summary>
public sealed class OdontogramEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private HttpClient _assistant = null!;
    private PatientDto _camila = null!;

    public async Task InitializeAsync()
    {
        _data = await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _assistant = await TestData.SignedInClientAsync(_factory, UserRole.Assistant);
        _camila = await PatientAsync("Camila", "809-555-0118");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _reception.Dispose();
        _dentist.Dispose();
        _assistant.Dispose();
        _factory.Dispose();
    }

    private string Url => $"/api/patients/{_camila.Id}/odontogram";

    [Fact]
    public async Task ANewPatient_HasAnEmptyChart()
    {
        var chart = (await _dentist.GetFromJsonAsync<OdontogramDto>(Url))!;

        Assert.Equal((0, 0, Dentitions.Permanent), (chart.Version, chart.LatestVersion, chart.Dentition));
        Assert.Empty(chart.Marks);
        Assert.Empty((await _dentist.GetFromJsonAsync<List<OdontogramVersionDto>>($"{Url}/versions"))!);
    }

    [Fact]
    public async Task EverySave_IsANewVersion_AndOldVersionsStayReadable()
    {
        var first = await SaveAsync(Chart(0, Mark(46, "od", ToothConditionNames.Caries, MarkStatuses.Finding), Mark(11, null, ToothConditionNames.Crown, MarkStatuses.Done)));
        var second = await SaveAsync(Chart(1, Mark(46, "OD", ToothConditionNames.Filling, MarkStatuses.Done), Mark(11, null, ToothConditionNames.Crown, MarkStatuses.Done)), note: "Resina OD en 46");

        Assert.Equal((1, 2), (first.Version, second.Version));
        Assert.Equal("Dentist a", second.RecordedBy);
        Assert.Equal("OD", second.Marks.Single(m => m.Tooth == 46).Surfaces);
        var old = (await _assistant.GetFromJsonAsync<OdontogramDto>($"{Url}?version=1"))!;
        Assert.Equal((1, 2), (old.Version, old.LatestVersion));
        Assert.Equal(ToothConditionNames.Caries, old.Marks.Single(m => m.Tooth == 46).Condition);
        var versions = (await _admin.GetFromJsonAsync<List<OdontogramVersionDto>>($"{Url}/versions"))!;
        Assert.Equal([2, 1], versions.Select(v => v.Version));
        Assert.Equal((0, 2, "Resina OD en 46"), (versions[0].Findings, versions[0].Done, versions[0].Note));
        Assert.Equal((1, 1), (versions[1].Findings, versions[1].Done));
        Assert.Equal(DateTimeKind.Utc, versions[0].RecordedAt.Kind);
        Assert.Equal(0, (await _dentist.GetFromJsonAsync<OdontogramDto>($"{Url}?version=0"))!.Version);
        Assert.Equal(HttpStatusCode.NotFound, (await _dentist.GetAsync($"{Url}?version=9")).StatusCode);
    }

    [Fact]
    public async Task SavingTheSameChart_AddsNoVersion()
    {
        await SaveAsync(Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding)));

        var again = await SaveAsync(Chart(1, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding)));

        Assert.Equal(1, again.Version);
        Assert.Single((await _dentist.GetFromJsonAsync<List<OdontogramVersionDto>>($"{Url}/versions"))!);
    }

    [Fact]
    public async Task AStaleScreen_Is409()
    {
        await SaveAsync(Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding)));

        var stale = await _dentist.PutAsJsonAsync(Url, Chart(0));

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(OdontogramErrorCodes.Outdated, await CodeAsync(stale));
    }

    [Theory]
    [InlineData(19, "O", ToothConditionNames.Caries, MarkStatuses.Finding, ClinicalErrorCodes.InvalidTooth)]
    [InlineData(46, null, ToothConditionNames.Caries, MarkStatuses.Finding, ClinicalErrorCodes.SurfacesRequired)]
    [InlineData(46, "O", ToothConditionNames.Crown, MarkStatuses.Done, ClinicalErrorCodes.InvalidSurfaces)]
    [InlineData(46, "X", ToothConditionNames.Caries, MarkStatuses.Finding, ClinicalErrorCodes.InvalidSurfaces)]
    [InlineData(46, null, "Cavity", MarkStatuses.Finding, OdontogramErrorCodes.InvalidCondition)]
    [InlineData(46, null, "0", MarkStatuses.Finding, OdontogramErrorCodes.InvalidCondition)]
    [InlineData(46, null, ToothConditionNames.Crown, "Planned", OdontogramErrorCodes.InvalidStatus)]
    public async Task AnInvalidMark_Is400(int tooth, string? surfaces, string condition, string status, string code)
    {
        var response = await _dentist.PutAsJsonAsync(Url, Chart(0, Mark(tooth, surfaces, condition, status)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await CodeAsync(response));
    }

    [Fact]
    public async Task ChartRules_Are400()
    {
        var twice = await _dentist.PutAsJsonAsync(Url, Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding), Mark(46, "D", ToothConditionNames.Caries, MarkStatuses.Finding)));
        var missing = await _dentist.PutAsJsonAsync(Url, Chart(0, Mark(36, null, ToothConditionNames.Missing, MarkStatuses.Done), Mark(36, null, ToothConditionNames.Crown, MarkStatuses.Done)));
        var dentition = Chart(0);
        dentition.Dentition = "Adult";

        Assert.Equal(OdontogramErrorCodes.DuplicateMark, await CodeAsync(twice));
        Assert.Equal(OdontogramErrorCodes.MissingToothMarked, await CodeAsync(missing));
        Assert.Equal(OdontogramErrorCodes.InvalidDentition, await CodeAsync(await _dentist.PutAsJsonAsync(Url, dentition)));
    }

    [Fact]
    public async Task TheVisit_MustBeThisPatients()
    {
        var luis = await PatientAsync("Luis", "809-555-0119");
        var luisVisit = await BookAsync(luis.Id, hour: 9);
        var camilaVisit = await BookAsync(_camila.Id, hour: 10);
        var request = Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding));

        request.AppointmentId = luisVisit.Id;
        var wrong = await _dentist.PutAsJsonAsync(Url, request);
        request.AppointmentId = camilaVisit.Id;
        var right = await SaveAsync(request);

        Assert.Equal(OdontogramErrorCodes.InvalidAppointment, await CodeAsync(wrong));
        Assert.Equal(camilaVisit.Id, right.AppointmentId);
    }

    [Fact]
    public async Task Pdf_PrintsAnyVersion()
    {
        await SaveAsync(Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding), Mark(36, null, ToothConditionNames.Missing, MarkStatuses.Done)));

        var latest = await _assistant.GetAsync($"{Url}/pdf");
        var empty = await _dentist.GetAsync($"{Url}/pdf?version=0");

        Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
        Assert.Equal("application/pdf", latest.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"odontograma-{_camila.RecordNumber}-v1.pdf", latest.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await latest.Content.ReadAsByteArrayAsync())[..4], StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _dentist.GetAsync($"{Url}/pdf?version=5")).StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Admin, HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Assistant, HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Receptionist, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Dentist, HttpStatusCode.OK, HttpStatusCode.OK)]
    public async Task ClinicalRolesRead_OnlyDentistsChart(UserRole role, HttpStatusCode read, HttpStatusCode write)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(read, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(read, (await client.GetAsync($"{Url}/versions")).StatusCode);
        Assert.Equal(read, (await client.GetAsync($"{Url}/pdf")).StatusCode);
        Assert.Equal(write, (await client.PutAsJsonAsync(Url, Chart(0))).StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_Gets404()
    {
        await SaveAsync(Chart(0, Mark(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding)));
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Url}/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Url}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(Url, Chart(1))).StatusCode);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/versions")]
    [InlineData("GET", "/pdf")]
    [InlineData("PUT", "")]
    public async Task Anonymous_Is401(string method, string suffix)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Url + suffix) { Content = method == "GET" ? null : JsonContent.Create(Chart(0)) };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    private static ToothMarkRequest Mark(int tooth, string? surfaces, string condition, string status)
        => new() { Tooth = tooth, Surfaces = surfaces, Condition = condition, Status = status };

    private static SaveOdontogramRequest Chart(int baseVersion, params ToothMarkRequest[] marks)
        => new() { BaseVersion = baseVersion, Dentition = Dentitions.Permanent, Marks = [.. marks] };

    private async Task<OdontogramDto> SaveAsync(SaveOdontogramRequest request, string? note = null)
    {
        request.Note = note;
        var response = await _dentist.PutAsJsonAsync(Url, request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OdontogramDto>())!;
    }

    private async Task<PatientDto> PatientAsync(string firstName, string phone)
        => (await (await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest
        {
            FirstName = firstName,
            LastName = "Vargas",
            Phone = phone,
        })).Content.ReadFromJsonAsync<PatientDto>())!;

    private async Task<AppointmentDto> BookAsync(Guid patientId, int hour)
    {
        var dentistId = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!).Id;
        var response = await _reception.PostAsJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            PatientId = patientId,
            BranchId = _data.BranchA.Id,
            DentistId = dentistId,
            Start = DateTime.Today.AddDays(30).AddHours(hour),
            DurationMinutes = 30,
        });
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AppointmentDto>())!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
}
