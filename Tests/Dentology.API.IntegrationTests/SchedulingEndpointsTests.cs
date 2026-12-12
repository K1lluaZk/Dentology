using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Agenda end to end: no double booking (409 with the clashing appointment), dentists only touch
/// their own appointments, chairs and hours are Admin only, other clinics answer 404.
/// </summary>
public sealed class SchedulingEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private readonly DateOnly _day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private PatientDto _camila = null!;
    private PatientDto _luis = null!;
    private ChairDto _chair1 = null!;
    private ChairDto _chair2 = null!;
    private DentistDto _dentistA = null!;

    public async Task InitializeAsync()
    {
        _data = await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _camila = await CreatePatientAsync("Camila", "Vargas");
        _luis = await CreatePatientAsync("Luis", "Ramírez");
        _chair1 = await CreateChairAsync("Sillón 01", 1);
        _chair2 = await CreateChairAsync("Sillón 02", 2);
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
    public async Task Book_ThenTheAgendaShowsItInLocalTime()
    {
        var response = await _reception.PostAsJsonAsync("/api/appointments", Booking(_camila.Id, _chair1.Id, 10));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.Equal("CT-0001", created.Number);
        Assert.Equal(At(10), created.Start);

        var agenda = (await _reception.GetFromJsonAsync<AgendaDto>($"/api/agenda?date={_day:yyyy-MM-dd}"))!;
        Assert.Equal(_data.BranchA.Id, agenda.BranchId);
        Assert.Equal(["Sillón 01", "Sillón 02"], agenda.Chairs.Select(c => c.Name));
        var shown = Assert.Single(agenda.Appointments);
        Assert.Equal(At(10), shown.Start);
        Assert.Equal("Camila Vargas", shown.PatientName);
        Assert.Equal("Sillón 01", shown.ChairName);
    }

    [Fact]
    public async Task DoubleBooking_TheSameChair_Is409WithTheClashingAppointment()
    {
        var first = await BookAsync(_camila.Id, _chair1.Id, 10);

        var response = await _reception.PostAsJsonAsync("/api/appointments", Booking(_luis.Id, _chair1.Id, 10, minute: 30));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(SchedulingErrorCodes.ChairBusy, problem.GetProperty("code").GetString());
        Assert.Equal(first.Id, problem.GetProperty("conflictWithId").GetGuid());
    }

    [Fact]
    public async Task DoubleBooking_TheSameDentist_Is409()
    {
        await BookAsync(_camila.Id, _chair1.Id, 10);

        var response = await _reception.PostAsJsonAsync("/api/appointments", Booking(_luis.Id, _chair2.Id, 10));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(SchedulingErrorCodes.DentistBusy, await CodeAsync(response));
    }

    [Fact]
    public async Task Reschedule_ToAFreeSlot_MovesIt_AndOntoATakenOne_Is409()
    {
        var first = await BookAsync(_camila.Id, _chair1.Id, 10);
        var moved = await _reception.PostAsJsonAsync($"/api/appointments/{first.Id}/reschedule", Move(_chair2.Id, 12));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal(At(12), (await moved.Content.ReadFromJsonAsync<AppointmentDto>())!.Start);

        var other = await BookAsync(_luis.Id, _chair1.Id, 9);
        var clash = await _reception.PostAsJsonAsync($"/api/appointments/{other.Id}/reschedule", Move(_chair2.Id, 12, minute: 30));

        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
    }

    [Fact]
    public async Task Cancel_FreesTheSlot()
    {
        var first = await BookAsync(_camila.Id, _chair1.Id, 10);

        var cancelled = await _reception.PostAsJsonAsync($"/api/appointments/{first.Id}/cancel", new CancelAppointmentRequest { Reason = "Viaje" });
        var again = await _reception.PostAsJsonAsync("/api/appointments", Booking(_luis.Id, _chair1.Id, 10));

        Assert.Equal("Cancelled", (await cancelled.Content.ReadFromJsonAsync<AppointmentDto>())!.Status);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task Cancel_WithoutAReason_Is400()
    {
        var first = await BookAsync(_camila.Id, _chair1.Id, 10);

        var response = await _reception.PostAsJsonAsync($"/api/appointments/{first.Id}/cancel", new CancelAppointmentRequest());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Block_ThenBookingInside_Is409_AndBlockingOverAnAppointment_Is409()
    {
        var block = await _reception.PostAsJsonAsync("/api/blocked-slots", Block(_chair1.Id, 8, 9));
        Assert.Equal(HttpStatusCode.Created, block.StatusCode);

        var inside = await _reception.PostAsJsonAsync("/api/appointments", Booking(_camila.Id, _chair1.Id, 8));
        Assert.Equal(SchedulingErrorCodes.SlotBlocked, await CodeAsync(inside));

        await BookAsync(_camila.Id, _chair2.Id, 10);
        var over = await _reception.PostAsJsonAsync("/api/blocked-slots", Block(null, 10, 11));
        Assert.Equal(SchedulingErrorCodes.BlockCoversAppointments, await CodeAsync(over));

        var id = (await block.Content.ReadFromJsonAsync<BlockedSlotDto>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await _reception.DeleteAsync($"/api/blocked-slots/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _reception.PostAsJsonAsync("/api/appointments", Booking(_luis.Id, _chair1.Id, 8))).StatusCode);
    }

    [Fact]
    public async Task Dentist_BooksForThemselves()
    {
        var response = await _dentist.PostAsJsonAsync("/api/appointments", Booking(_camila.Id, _chair1.Id, 10));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Dentist_CannotTouchAnotherDentistsAppointment_Is403()
    {
        var otherDentist = await CreateDentistAsync();
        var request = Booking(_camila.Id, _chair1.Id, 10);
        request.DentistId = otherDentist;
        var theirs = (await (await _reception.PostAsJsonAsync("/api/appointments", request)).Content.ReadFromJsonAsync<AppointmentDto>())!;

        var create = await _dentist.PostAsJsonAsync("/api/appointments", request);
        var cancel = await _dentist.PostAsJsonAsync($"/api/appointments/{theirs.Id}/cancel", new CancelAppointmentRequest { Reason = "x" });

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(SchedulingErrorCodes.NotYourAppointment, await CodeAsync(cancel));
        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
    }

    [Fact]
    public async Task WorkingHours_AreEnforcedOnceSet()
    {
        var week = new SaveWorkingPeriodsRequest
        {
            Periods = [new(_data.BranchA.Id, _day.DayOfWeek, new TimeOnly(8, 0), new TimeOnly(12, 0))],
        };
        var saved = await _admin.PutAsJsonAsync($"/api/dentists/{_dentistA.Id}/working-periods", week);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var late = await _reception.PostAsJsonAsync("/api/appointments", Booking(_camila.Id, _chair1.Id, 12));

        Assert.Equal(SchedulingErrorCodes.OutsideWorkingHours, await CodeAsync(late));
    }

    [Theory]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task NonAdmin_CannotChangeChairsOrHours_Is403(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var chair = await client.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = "Sillón 09" });
        var rename = await client.PutAsJsonAsync($"/api/chairs/{_chair1.Id}", new SaveChairRequest { Name = "Otro" });
        var hours = await client.PutAsJsonAsync($"/api/dentists/{_dentistA.Id}/working-periods", new SaveWorkingPeriodsRequest());

        Assert.Equal(HttpStatusCode.Forbidden, chair.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rename.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, hours.StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_SeesNothing_AndGets404()
    {
        var first = await BookAsync(_camila.Id, _chair1.Id, 10);
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist, "b");

        var agenda = (await other.GetFromJsonAsync<AgendaDto>($"/api/agenda?date={_day:yyyy-MM-dd}"))!;
        Assert.Equal(_data.BranchB.Id, agenda.BranchId);
        Assert.Empty(agenda.Appointments);
        Assert.Empty(agenda.Chairs);
        Assert.Empty((await other.GetFromJsonAsync<List<ChairDto>>("/api/chairs"))!);
        Assert.DoesNotContain((await other.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!, d => d.Id == _dentistA.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/appointments/{first.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/appointments/{first.Id}/cancel", new CancelAppointmentRequest { Reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/agenda?branchId={_data.BranchA.Id}")).StatusCode);

        var booking = Booking(_camila.Id, null, 10);
        booking.BranchId = _data.BranchB.Id;
        Assert.Equal(SchedulingErrorCodes.InvalidPatient, await CodeAsync(await other.PostAsJsonAsync("/api/appointments", booking)));
    }

    [Theory]
    [InlineData("/api/agenda")]
    [InlineData("/api/chairs")]
    [InlineData("/api/dentists")]
    public async Task Anonymous_Is401(string url)
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private DateTime At(int hour, int minute = 0) => _day.ToDateTime(new TimeOnly(hour, minute));

    private CreateAppointmentRequest Booking(Guid patientId, Guid? chairId, int hour, int minute = 0) => new()
    {
        PatientId = patientId,
        BranchId = _data.BranchA.Id,
        DentistId = _dentistA.Id,
        ChairId = chairId,
        Start = At(hour, minute),
        DurationMinutes = 60,
        Reason = "Limpieza",
    };

    private RescheduleAppointmentRequest Move(Guid chairId, int hour, int minute = 0) => new()
    {
        DentistId = _dentistA.Id,
        ChairId = chairId,
        Start = At(hour, minute),
        DurationMinutes = 60,
    };

    private CreateBlockedSlotRequest Block(Guid? chairId, int fromHour, int toHour) => new()
    {
        BranchId = _data.BranchA.Id,
        ChairId = chairId,
        Start = At(fromHour),
        End = At(toHour),
        Reason = "Mantenimiento",
    };

    private async Task<AppointmentDto> BookAsync(Guid patientId, Guid chairId, int hour)
    {
        var response = await _reception.PostAsJsonAsync("/api/appointments", Booking(patientId, chairId, hour));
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

    private async Task<ChairDto> CreateChairAsync(string name, int order)
    {
        var response = await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = name, SortOrder = order });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChairDto>())!;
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
