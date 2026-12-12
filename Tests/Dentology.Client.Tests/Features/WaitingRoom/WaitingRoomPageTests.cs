using System.Security.Claims;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Features.WaitingRoom;
using Dentology.Client.Shared.Auth;
using Dentology.Client.Tests.Auth;
using Dentology.Client.Tests.Features.Patients;
using Dentology.Client.Tests.Features.Schedule;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.WaitingRoom;

/// <summary>"Now" is Monday 10:18 at the branch.</summary>
public class WaitingRoomPageTests : SpanishTestContext
{
    private static readonly Guid LuciaId = Guid.NewGuid();
    private readonly FakeSchedulingApi _api = new();
    private readonly FakeScheduleLiveUpdates _live = new();
    private readonly FakePatientsApi _patients = new();
    private readonly AppointmentDto _mariana;
    private readonly AppointmentDto _pablo;
    private readonly AppointmentDto _camila;
    private readonly AppointmentDto _ana;

    public WaitingRoomPageTests()
    {
        _mariana = Waiting("Mariana Santos", 9, 56) with { Reason = "Profilaxis" };
        _pablo = Waiting("Pablo Mejía", 10, 5) with { DentistId = null, DentistName = null, ChairId = null, ChairName = null, IsWalkIn = true };
        _camila = FakeSchedulingApi.Appointment("Camila Vargas", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 9, 60, "InTreatment") with
        {
            TreatmentStartedAt = FakeSchedulingApi.At(10, 2),
        };
        _ana = FakeSchedulingApi.Appointment("Ana López", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 11, 30, "Confirmed") with { PatientId = LuciaId };
        _api.Agenda = FakeSchedulingApi.Day([_ana, _pablo, _camila, _mariana], []) with { Now = FakeSchedulingApi.At(10, 18) };
        _patients.Patients.Add(new PatientListItemDto(LuciaId, "HC-0009", "Ana López", null, null, null, 40));
        Services.AddSingleton<ISchedulingApi>(_api);
        Services.AddSingleton<IScheduleLiveUpdates>(_live);
        Services.AddSingleton<IPatientsApi>(_patients);
        Services.AddSingleton<ISessionService>(new FakeSessionService());
    }

    private IRenderedComponent<WaitingRoomPage> RenderAs(string role, Guid? userId = null)
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("Usuario").SetRoles(role);
        if (userId is { } id)
        {
            auth.SetClaims(new Claim("sub", id.ToString()));
        }

        return Render<WaitingRoomPage>();
    }

    [Fact]
    public void Kpis_CountWhoIsWaitingAndForHowLong()
    {
        var cut = RenderAs(Roles.Receptionist);

        var kpis = cut.FindAll(".kpi");
        Assert.Equal("2", kpis[0].QuerySelector(".kpi-value")!.TextContent);
        Assert.Equal("1 con cita · 1 sin cita previa", kpis[0].QuerySelector(".kpi-detail")!.TextContent);
        Assert.Equal("22 min", kpis[1].QuerySelector(".kpi-value")!.TextContent);
        Assert.Equal("Mariana Santos · desde las 09:56", kpis[1].QuerySelector(".kpi-detail")!.TextContent);
        Assert.Equal("1", kpis[2].QuerySelector(".kpi-value")!.TextContent);
        Assert.Equal("Camila Vargas · Sillón 02", kpis[2].QuerySelector(".kpi-detail")!.TextContent);
        Assert.Equal(["En sala de espera · 2", "En atención · 1", "Próximas citas · 1"], cut.FindAll(".tab").Select(t => t.TextContent.Trim()));
    }

    [Fact]
    public void WaitingList_ShowsTimersAndTheNextStep()
    {
        var cut = RenderAs(Roles.Receptionist);

        var rows = cut.FindAll(".room-table tbody tr");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Mariana Santos", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("22 min", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Con cita · 09:00", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("Pasar a atención →", rows[0].QuerySelector(".row-action button")!.TextContent.Trim());
        Assert.Contains("Sin cita previa", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("Por asignar", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("Asignar sillón", rows[1].QuerySelector(".row-action button")!.TextContent.Trim());
    }

    [Fact]
    public void StartTreatment_MovesThePatientToTreatment()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.Find(".room-table tbody tr .row-action button").Click();

        Assert.Equal(("start-treatment", _mariana.Id), Assert.Single(_api.StatusChanges));
        Assert.Equal("En atención · 2", cut.Find(".tab[aria-selected=true]").TextContent.Trim());
    }

    [Theory]
    [InlineData(Roles.Assistant, 1)]
    [InlineData(Roles.Receptionist, 0)]
    public void TreatmentTab_LinksToTheClinicalNote_ForClinicalRoles(string role, int links)
    {
        var cut = RenderAs(role);

        cut.InvokeAsync(() => cut.FindAll(".tab")[1].Click());

        Assert.Equal(links, cut.FindAll($"a[href='atencion/{_camila.Id}']").Count);
    }

    [Fact]
    public void AssignChair_ThenTheWalkInCanBeTreated()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.FindAll(".room-table tbody tr")[1].QuerySelector(".row-action button")!.Click();
        var selects = cut.FindAll(".room-panel select");
        selects[0].Change(FakeSchedulingApi.Carlos.ToString());
        cut.FindAll(".room-panel select")[1].Change(FakeSchedulingApi.Chair1.ToString());
        cut.Find(".room-panel form").Submit();

        var (id, request) = Assert.Single(_api.Assigns);
        Assert.Equal(_pablo.Id, id);
        Assert.Equal(FakeSchedulingApi.Carlos, request.DentistId);
        Assert.Equal(FakeSchedulingApi.Chair1, request.ChairId);
        Assert.Equal("Pasar a atención →", cut.FindAll(".room-table tbody tr")[1].QuerySelector(".row-action button")!.TextContent.Trim());
    }

    [Fact]
    public void Upcoming_CheckInFromTheList()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.FindAll(".tab")[2].Click();
        Assert.Contains("Confirmada", cut.Find(".room-table tbody tr").TextContent, StringComparison.Ordinal);
        cut.Find(".room-table tbody tr .row-action button").Click();

        Assert.Equal(("check-in", _ana.Id), Assert.Single(_api.StatusChanges));
        Assert.Equal("En sala de espera · 3", cut.Find(".tab[aria-selected=true]").TextContent.Trim());
    }

    [Fact]
    public void NextAppointmentCard_RegistersTheArrival()
    {
        var cut = RenderAs(Roles.Receptionist);

        Assert.Equal("Próxima cita · 11:00", cut.Find(".room-panel .panel-eyebrow").TextContent);
        cut.Find(".room-panel .btn-primary").Click();

        Assert.Equal(("check-in", _ana.Id), Assert.Single(_api.StatusChanges));
    }

    [Fact]
    public void ArrivalForm_PatientWithAppointmentToday_ChecksItIn()
    {
        var cut = RenderAs(Roles.Receptionist);
        cut.Find(".page-header .btn-primary").Click();

        PickPatient(cut, "Ana");
        Assert.Equal("true", cut.FindAll(".segmented .btn")[0].GetAttribute("aria-pressed"));
        cut.InvokeAsync(() => cut.Find(".room-panel form").Submit());

        Assert.Equal(("check-in", _ana.Id), Assert.Single(_api.StatusChanges));
        Assert.Empty(_api.WalkIns);
    }

    [Fact]
    public void ArrivalForm_WithoutAppointment_RegistersAWalkIn()
    {
        _patients.Patients.Add(new PatientListItemDto(Guid.NewGuid(), "HC-0010", "Lucía Rosario", null, null, null, 30));
        var cut = RenderAs(Roles.Receptionist);
        cut.Find(".page-header .btn-primary").Click();

        PickPatient(cut, "Lucía");
        Assert.True(cut.FindAll(".segmented .btn")[0].HasAttribute("disabled"));
        Assert.Contains("Se creará una cita a las 10:15", cut.Find(".room-panel").TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.Find(".room-panel input[maxlength='200']").Change("Dolor dental"));
        cut.InvokeAsync(() => cut.Find(".room-panel form").Submit());

        var walkIn = Assert.Single(_api.WalkIns);
        Assert.Equal("Dolor dental", walkIn.Reason);
        Assert.Null(walkIn.DentistId);
        Assert.Equal(FakeSchedulingApi.BranchId, walkIn.BranchId);
    }

    [Fact]
    public void Dentist_ActsOnlyOnTheirOwnPatients_AndUnassignedWalkIns()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Ana);

        var rows = cut.FindAll(".room-table tbody tr");
        Assert.Null(rows[0].QuerySelector(".row-action button"));
        Assert.NotNull(rows[1].QuerySelector(".row-action button"));
    }

    [Fact]
    public void Search_FiltersTheList()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.Find(".room-search input").Input("pablo");

        Assert.Contains("Pablo Mejía", Assert.Single(cut.FindAll(".room-table tbody tr")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ALiveChange_ReloadsTheRoom()
    {
        var cut = RenderAs(Roles.Assistant);
        _api.Agenda = _api.Agenda with { Appointments = [.. _api.Agenda.Appointments.Where(a => a.Id != _mariana.Id)] };

        cut.InvokeAsync(() => _live.PushAsync(new ScheduleChangedMessage(FakeSchedulingApi.BranchId, FakeSchedulingApi.Monday, _mariana.Id)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".room-table tbody tr")));
        Assert.Equal("En vivo", cut.Find(".live-badge").TextContent);
    }

    /// <summary>Types in the search (debounced 250 ms), waits for the results and picks the first.</summary>
    private static void PickPatient(IRenderedComponent<WaitingRoomPage> cut, string search)
    {
        cut.InvokeAsync(() => cut.Find(".room-panel input[type=search]").Input(search));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".patient-results button")), TimeSpan.FromSeconds(5));
        cut.InvokeAsync(() => cut.Find(".patient-results button").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".picked-patient")));
    }

    private static AppointmentDto Waiting(string name, int hour, int minute)
        => FakeSchedulingApi.Appointment(name, FakeSchedulingApi.Carlos, FakeSchedulingApi.Chair1, 9, 30, "InWaitingRoom") with
        {
            CheckedInAt = FakeSchedulingApi.At(hour, minute),
        };
}
