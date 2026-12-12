using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Appointment lifecycle end to end: confirm → arrival → treatment, walk-ins, no-show, history,
/// dentist ownership (403), other clinics (404), anonymous (401), and the live ScheduleHub push.
/// Check-in only works on the branch's local day, so "today" appointments start at the current
/// 5-minute step and last 5 minutes (they still fit the day until 23:55 local).
/// </summary>
public sealed class AppointmentLifecycleEndpointsTests : IAsyncLifetime, IDisposable
{
    private static readonly TimeZoneInfo BranchZone = TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private PatientDto _camila = null!;
    private PatientDto _luis = null!;
    private ChairDto _chair = null!;
    private DentistDto _dentistA = null!;

    public async Task InitializeAsync()
    {
        _data = await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _camila = await CreatePatientAsync("Camila", "Vargas");
        _luis = await CreatePatientAsync("Luis", "Ramírez");
        var chair = await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = "Sillón 01", SortOrder = 1 });
        _chair = (await chair.Content.ReadFromJsonAsync<ChairDto>())!;
        _dentistA = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _reception.Dispose();
        _dentist.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task FullDay_ConfirmArriveTreat_WritesTheHistory()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);

        var confirmed = await PostAsync<AppointmentDto>(_reception, $"/api/appointments/{appointment.Id}/confirm");
        var arrived = await PostAsync<AppointmentDto>(_reception, $"/api/appointments/{appointment.Id}/check-in");
        var treated = await PostAsync<AppointmentDto>(_dentist, $"/api/appointments/{appointment.Id}/start-treatment");

        Assert.Equal("Confirmed", confirmed.Status);
        Assert.Equal("InWaitingRoom", arrived.Status);
        Assert.NotNull(arrived.CheckedInAt);
        Assert.Equal("InTreatment", treated.Status);
        Assert.NotNull(treated.TreatmentStartedAt);

        var history = (await _reception.GetFromJsonAsync<List<AppointmentHistoryDto>>($"/api/appointments/{appointment.Id}/history"))!;
        Assert.Equal(["Scheduled", "Confirmed", "InWaitingRoom", "InTreatment"], history.Select(h => h.ToStatus));
        Assert.Null(history[0].FromStatus);
        Assert.All(history, h => Assert.False(string.IsNullOrEmpty(h.ChangedBy)));
    }

    [Fact]
    public async Task InvalidTransition_Is409()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);

        var response = await _reception.PostAsync($"/api/appointments/{appointment.Id}/start-treatment", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(SchedulingErrorCodes.InvalidTransition, await CodeAsync(response));
    }

    [Fact]
    public async Task CheckIn_OnAnotherDay_Is400()
    {
        var request = Booking(_camila.Id, _chair.Id, LocalNowStep().AddDays(3));
        var appointment = (await (await _reception.PostAsJsonAsync("/api/appointments", request)).Content.ReadFromJsonAsync<AppointmentDto>())!;

        var response = await _reception.PostAsync($"/api/appointments/{appointment.Id}/check-in", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SchedulingErrorCodes.NotToday, await CodeAsync(response));
    }

    [Fact]
    public async Task NoShow_NeedsAReason_AndKeepsIt()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);

        var empty = await _reception.PostAsJsonAsync($"/api/appointments/{appointment.Id}/no-show", new NoShowRequest());
        var marked = await _reception.PostAsJsonAsync($"/api/appointments/{appointment.Id}/no-show", new NoShowRequest { Reason = "No contestó" });

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var dto = (await marked.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.Equal("NoShow", dto.Status);
        Assert.Equal("No contestó", dto.NoShowReason);
    }

    [Fact]
    public async Task WalkIn_WaitsWithoutChair_ThenAssignAndTreat()
    {
        var created = await _reception.PostAsJsonAsync("/api/appointments/walk-in", new WalkInRequest
        {
            PatientId = _luis.Id,
            BranchId = _data.BranchA.Id,
            DurationMinutes = 5,
            Reason = "Dolor",
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var walkIn = (await created.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.True(walkIn.IsWalkIn);
        Assert.Equal("InWaitingRoom", walkIn.Status);
        Assert.Null(walkIn.DentistId);

        var early = await _reception.PostAsync($"/api/appointments/{walkIn.Id}/start-treatment", null);
        Assert.Equal(SchedulingErrorCodes.AssignmentRequired, await CodeAsync(early));

        var assigned = await _reception.PostAsJsonAsync($"/api/appointments/{walkIn.Id}/assign", new AssignAppointmentRequest
        {
            DentistId = _dentistA.Id,
            ChairId = _chair.Id,
        });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

        var treated = await PostAsync<AppointmentDto>(_dentist, $"/api/appointments/{walkIn.Id}/start-treatment");
        Assert.Equal("InTreatment", treated.Status);
    }

    [Fact]
    public async Task Dentist_CannotMoveAnotherDentistsAppointmentAlong_Is403()
    {
        var otherDentist = await CreateDentistAsync();
        var request = Booking(_camila.Id, _chair.Id, LocalNowStep());
        request.DentistId = otherDentist;
        var theirs = (await (await _reception.PostAsJsonAsync("/api/appointments", request)).Content.ReadFromJsonAsync<AppointmentDto>())!;

        foreach (var action in new[] { "confirm", "check-in" })
        {
            var response = await _dentist.PostAsync($"/api/appointments/{theirs.Id}/{action}", null);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(SchedulingErrorCodes.NotYourAppointment, await CodeAsync(response));
        }
    }

    [Fact]
    public async Task AnotherClinic_Gets404()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist, "b");

        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/appointments/{appointment.Id}/confirm", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/appointments/{appointment.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/appointments/{appointment.Id}/history")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await other.PostAsJsonAsync($"/api/appointments/{appointment.Id}/assign", new AssignAppointmentRequest())).StatusCode);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("check-in")]
    [InlineData("start-treatment")]
    [InlineData("no-show")]
    [InlineData("assign")]
    [InlineData("walk-in")]
    public async Task Anonymous_Is401(string action)
    {
        using var client = _factory.CreateClient();
        var url = action == "walk-in" ? "/api/appointments/walk-in" : $"/api/appointments/{Guid.NewGuid()}/{action}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(url, new { })).StatusCode);
    }

    [Fact]
    public async Task Anonymous_CannotOpenTheScheduleHub()
    {
        var connection = HubConnection(token: null);

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => connection.StartAsync());
    }

    /// <summary>Acceptance: a change at the front desk reaches the dentist's screen in under 2 seconds.</summary>
    [Fact]
    public async Task CheckIn_AtTheFrontDesk_ReachesTheDentistWithin2Seconds()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);
        await using var connection = HubConnection(_dentist.DefaultRequestHeaders.Authorization!.Parameter);
        var received = new TaskCompletionSource<ScheduleChangedMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<ScheduleChangedMessage>(ScheduleHubContract.ScheduleChanged, message => received.TrySetResult(message));
        await connection.StartAsync();
        await connection.InvokeAsync(ScheduleHubContract.JoinBranch, _data.BranchA.Id);

        var started = TimeProvider.System.GetTimestamp();
        Assert.Equal(HttpStatusCode.OK, (await _reception.PostAsync($"/api/appointments/{appointment.Id}/check-in", null)).StatusCode);
        var message = await received.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(2));
        Assert.Equal(_data.BranchA.Id, message.BranchId);
        Assert.Equal(appointment.Id, message.AppointmentId);
        Assert.Equal(DateOnly.FromDateTime(appointment.Start), message.Date);
    }

    [Fact]
    public async Task ScheduleHub_DoesNotLeakChangesToAnotherClinic()
    {
        var appointment = await BookTodayAsync(_camila.Id, _chair.Id);
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist, "b");
        await using var connection = HubConnection(other.DefaultRequestHeaders.Authorization!.Parameter);
        var received = new TaskCompletionSource<ScheduleChangedMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<ScheduleChangedMessage>(ScheduleHubContract.ScheduleChanged, message => received.TrySetResult(message));
        await connection.StartAsync();

        // Clinic B asks for clinic A's branch id: groups are keyed by the caller's own clinic, so nothing arrives.
        await connection.InvokeAsync(ScheduleHubContract.JoinBranch, _data.BranchA.Id);
        await _reception.PostAsync($"/api/appointments/{appointment.Id}/confirm", null);

        await Assert.ThrowsAsync<TimeoutException>(() => received.Task.WaitAsync(TimeSpan.FromMilliseconds(500)));
    }

    private HubConnection HubConnection(string? token)
        => new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, ScheduleHubContract.Path), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                if (token is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                }
            })
            .Build();

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<T> PostAsync<T>(HttpClient client, string url)
    {
        var response = await client.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    /// <summary>The branch's local time now, floored to the 5-minute grid.</summary>
    private static DateTime LocalNowStep()
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone);
        return now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
    }

    private CreateAppointmentRequest Booking(Guid patientId, Guid? chairId, DateTime start) => new()
    {
        PatientId = patientId,
        BranchId = _data.BranchA.Id,
        DentistId = _dentistA.Id,
        ChairId = chairId,
        Start = start,
        DurationMinutes = 5,
        Reason = "Limpieza",
    };

    private async Task<AppointmentDto> BookTodayAsync(Guid patientId, Guid chairId)
    {
        var response = await _reception.PostAsJsonAsync("/api/appointments", Booking(patientId, chairId, LocalNowStep()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentDto>())!;
    }

    private async Task<PatientDto> CreatePatientAsync(string firstName, string lastName)
    {
        var response = await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest
        {
            FirstName = firstName,
            LastName = lastName,
            Phone = "809-555-0118",
        });
        return (await response.Content.ReadFromJsonAsync<PatientDto>())!;
    }

    private async Task<Guid> CreateDentistAsync()
    {
        var response = await _admin.PostAsJsonAsync("/api/users", new Contracts.Dtos.Users.CreateUserRequest
        {
            Email = "ana@clinica-a.do",
            FullName = "Dra. Ana Gómez",
            Role = "Dentist",
            Password = "Clave1234",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
