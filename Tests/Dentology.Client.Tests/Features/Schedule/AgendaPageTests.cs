using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Client.Tests.Auth;
using Dentology.Client.Tests.Features.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Schedule;

public class AgendaPageTests : SpanishTestContext
{
    private readonly FakeSchedulingApi _api = new();
    private readonly FakeScheduleLiveUpdates _live = new();

    public AgendaPageTests()
    {
        Services.AddSingleton<ISchedulingApi>(_api);
        Services.AddSingleton<IScheduleLiveUpdates>(_live);
        Services.AddSingleton<IPatientsApi>(new FakePatientsApi());
        Services.AddSingleton<ISessionService>(new FakeSessionService());
    }

    private IRenderedComponent<AgendaPage> RenderAs(string role, Guid? userId = null)
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("Usuario").SetRoles(role);
        if (userId is { } id)
        {
            auth.SetClaims(new Claim("sub", id.ToString()));
        }

        return Render<AgendaPage>();
    }

    [Fact]
    public void ShowsOneColumnPerChair_WithStatusColoredBlocks()
    {
        var cut = RenderAs(Roles.Receptionist);

        Assert.Equal("Lunes, 14 de diciembre de 2026", cut.Find(".agenda-date").TextContent);
        Assert.Equal(["Sillón 01", "Sillón 02"], cut.FindAll(".column-head b").Select(b => b.TextContent));
        var camila = cut.Find(".slot.appointment:first-child, .slot.appointment");
        Assert.Contains("status-scheduled", camila.ClassName, StringComparison.Ordinal);
        Assert.Contains("08:00–09:00 · Agendada", camila.TextContent, StringComparison.Ordinal);
        var cancelled = cut.FindAll(".slot.appointment").Single(e => e.TextContent.Contains("Ana López", StringComparison.Ordinal));
        Assert.Contains("status-cancelled", cancelled.ClassName, StringComparison.Ordinal);
        Assert.Contains("Motivo: Viaje", cancelled.TextContent, StringComparison.Ordinal);
        Assert.Contains("Mantenimiento", cut.Find(".slot.block").TextContent, StringComparison.Ordinal);
        Assert.Equal("2 citas activas", cut.Find(".summary-count").TextContent);
    }

    [Fact]
    public void Receptionist_CanDragPendingAppointmentsOnly()
    {
        var cut = RenderAs(Roles.Receptionist);

        var movable = cut.FindAll(".slot.movable").Select(e => e.GetAttribute("aria-label")).ToList();
        Assert.Equal(2, movable.Count);
        Assert.DoesNotContain(movable, label => label!.Contains("Ana López", StringComparison.Ordinal));
    }

    [Fact]
    public void Dentist_CanDragOnlyTheirOwnAppointments()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Carlos);

        var movable = Assert.Single(cut.FindAll(".slot.movable"));
        Assert.Contains("Camila Vargas", movable.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Dropping_ReschedulesWithTheSameLength()
    {
        var cut = RenderAs(Roles.Receptionist);
        var camila = _api.Agenda.Appointments[0];

        cut.Find($"[data-id='{camila.Id}']").TriggerEvent("ondragstart", new DragEventArgs { OffsetY = 10 });
        cut.Find($"[data-chair='{FakeSchedulingApi.Chair2}']").TriggerEvent("ondrop", new DragEventArgs { OffsetY = (64 * 3) + 10 });

        var (id, request) = Assert.Single(_api.Reschedules);
        Assert.Equal(camila.Id, id);
        Assert.Equal(FakeSchedulingApi.Chair2, request.ChairId);
        Assert.Equal(FakeSchedulingApi.At(11), request.Start);
        Assert.Equal(60, request.DurationMinutes);
        Assert.Equal(FakeSchedulingApi.Carlos, request.DentistId);
    }

    [Fact]
    public void DroppingOnATakenSlot_ExplainsWhy()
    {
        _api.RescheduleError = new ApiError(HttpStatusCode.Conflict, "chair_busy", new Dictionary<string, JsonElement>());
        var cut = RenderAs(Roles.Receptionist);
        var camila = _api.Agenda.Appointments[0];

        cut.Find($"[data-id='{camila.Id}']").TriggerEvent("ondragstart", new DragEventArgs { OffsetY = 0 });
        cut.Find($"[data-chair='{FakeSchedulingApi.Chair2}']").TriggerEvent("ondrop", new DragEventArgs { OffsetY = 64 * 2 });

        Assert.Equal("El sillón ya está ocupado en ese horario.", cut.Find(".agenda-message").TextContent);
        Assert.Equal(2, _api.AgendaRequests.Count);
    }

    [Fact]
    public void ClickingAnEmptySlot_OpensTheFormOnThatChairAndTime()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.Find($"[data-chair='{FakeSchedulingApi.Chair2}']").Click(new MouseEventArgs { OffsetY = (64 * 5) + 40 });

        Assert.Equal("Nueva cita", cut.Find(".panel-eyebrow").TextContent);
        Assert.Equal(FakeSchedulingApi.Chair2.ToString(), cut.FindAll(".panel-form select")[1].GetAttribute("value"));
        Assert.Equal("13:30:00", cut.Find(".panel-form input[type=time]").GetAttribute("value"));
    }

    [Fact]
    public void Cancelling_NeedsAReason()
    {
        var cut = RenderAs(Roles.Receptionist);
        cut.FindAll(".slot.appointment")[0].Click();
        Button(cut, "Cancelar cita…").Click();

        cut.Find(".panel-form").Submit();
        Assert.Equal("Escribe el motivo de la cancelación.", cut.Find(".form-error").TextContent);
        Assert.Empty(_api.Cancels);

        cut.Find(".panel-form input").Change("El paciente viajó");
        cut.Find(".panel-form").Submit();
        Assert.Equal("El paciente viajó", Assert.Single(_api.Cancels).Request.Reason);
    }

    [Fact]
    public void PendingAppointmentToday_OffersArrivalConfirmNoShowAndCancel()
    {
        var cut = RenderAs(Roles.Receptionist);

        cut.FindAll(".slot.appointment")[0].Click();

        Assert.Equal(
            ["Registrar llegada", "Confirmar", "Mover", "No asistió…", "Cancelar cita…"],
            cut.FindAll(".panel-actions button").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void BeforeItsStart_NoShowIsNotOffered()
    {
        _api.Agenda = _api.Agenda with { Now = FakeSchedulingApi.At(9, 30) };
        var cut = RenderAs(Roles.Receptionist);

        cut.FindAll(".slot.appointment").Single(e => e.TextContent.Contains("Luis Ramírez", StringComparison.Ordinal)).Click();

        Assert.DoesNotContain(cut.FindAll(".panel-actions button"), b => b.TextContent.Contains("No asistió", StringComparison.Ordinal));
    }

    [Fact]
    public void OnAnotherDay_ArrivalIsNotOffered()
    {
        _api.Agenda = _api.Agenda with { Now = FakeSchedulingApi.At(11, 30).AddDays(-1) };
        var cut = RenderAs(Roles.Receptionist);

        cut.FindAll(".slot.appointment")[0].Click();

        Assert.DoesNotContain(cut.FindAll(".panel-actions button"), b => b.TextContent.Contains("Registrar llegada", StringComparison.Ordinal));
    }

    [Fact]
    public void CheckIn_MovesTheAppointmentToTheWaitingRoom()
    {
        var cut = RenderAs(Roles.Receptionist);
        var camila = _api.Agenda.Appointments[0];

        cut.FindAll(".slot.appointment")[0].Click();
        Button(cut, "Registrar llegada").Click();

        Assert.Equal(("check-in", camila.Id), Assert.Single(_api.StatusChanges));
        Assert.Equal("En sala de espera", cut.Find(".panel-details .status-badge").TextContent);
        Assert.Equal(["Pasar a atención →", "Asignar"], cut.FindAll(".panel-actions button").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void NoShow_NeedsAReason()
    {
        var cut = RenderAs(Roles.Receptionist);
        cut.FindAll(".slot.appointment")[0].Click();
        Button(cut, "No asistió…").Click();

        cut.Find(".panel-form").Submit();
        Assert.Equal("Escribe el motivo de la ausencia.", cut.Find(".form-error").TextContent);
        cut.Find(".panel-form input").Change("No contestó");
        cut.Find(".panel-form").Submit();

        Assert.Equal("No contestó", Assert.Single(_api.NoShows).Reason);
        Assert.Equal("No asistió", cut.Find(".panel-details .status-badge").TextContent);
    }

    [Fact]
    public void ARefusedChange_ExplainsWhy()
    {
        _api.ActionError = new ApiError(HttpStatusCode.Conflict, "invalid_transition", new Dictionary<string, JsonElement>());
        var cut = RenderAs(Roles.Receptionist);
        cut.FindAll(".slot.appointment")[0].Click();

        Button(cut, "Confirmar").Click();

        Assert.Equal("La cita ya cambió de estado. Recarga para ver su estado actual.", cut.Find(".panel-details .alert-error").TextContent);
    }

    [Fact]
    public void History_ListsEachChangeWithWhoAndWhy()
    {
        _api.History =
        [
            new(null, "Scheduled", FakeSchedulingApi.At(9), "Laura Peña", null),
            new("Scheduled", "Cancelled", FakeSchedulingApi.At(10, 15), "Laura Peña", "Viaje"),
        ];
        var cut = RenderAs(Roles.Receptionist);
        cut.FindAll(".slot.appointment")[0].Click();

        Button(cut, "Ver historial").Click();

        var entries = cut.FindAll(".history-list li");
        Assert.Equal(2, entries.Count);
        Assert.Contains("Agendada", entries[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("09:00 · Laura Peña", entries[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Viaje", entries[1].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ALiveChangeForTheDayOnScreen_ReloadsIt()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Carlos);
        Assert.Equal(FakeSchedulingApi.BranchId, Assert.Single(_live.WatchedBranches));
        _api.Agenda = _api.Agenda with { Appointments = [.. _api.Agenda.Appointments.Select(a => a with { Status = "InWaitingRoom" })] };

        cut.InvokeAsync(() => _live.PushAsync(new ScheduleChangedMessage(FakeSchedulingApi.BranchId, FakeSchedulingApi.Monday, null)));

        cut.WaitForAssertion(() => Assert.Contains("status-in-waiting-room", cut.FindAll(".slot.appointment")[0].ClassName, StringComparison.Ordinal));
        Assert.Equal(2, _api.AgendaRequests.Count);
    }

    [Fact]
    public void ALiveChangeForAnotherDay_IsIgnored()
    {
        RenderAs(Roles.Receptionist);

        _live.PushAsync(new ScheduleChangedMessage(FakeSchedulingApi.BranchId, FakeSchedulingApi.Monday.AddDays(1), null));

        Assert.Single(_api.AgendaRequests);
    }

    [Fact]
    public void WhileTheHubConnects_TheAgendaIsAlreadyShown()
    {
        _live.Connecting = new TaskCompletionSource();

        var cut = RenderAs(Roles.Receptionist);

        Assert.Equal(3, cut.FindAll(".slot.appointment").Count);
        _live.Connecting.SetResult();
    }

    [Fact]
    public void TheLiveBadge_FollowsTheConnection()
    {
        var cut = RenderAs(Roles.Receptionist);
        Assert.Equal("En vivo", cut.Find(".live-badge").TextContent);

        cut.InvokeAsync(() => _live.SetLive(false));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".live-badge")));
    }

    [Fact]
    public void DentistBlocks_OnlyTheirOwnTime()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Carlos);

        cut.FindAll(".page-header .actions button")[0].Click();
        Assert.Equal(["Dr. Carlos Méndez"], cut.FindAll(".panel-form select option").Select(o => o.TextContent));
        cut.Find(".panel-form input[maxlength='200']").Change("Congreso");
        cut.Find(".panel-form").Submit();

        var block = Assert.Single(_api.Blocks);
        Assert.Equal(FakeSchedulingApi.Carlos, block.DentistId);
        Assert.Null(block.ChairId);
    }

    [Fact]
    public void NextDay_LoadsTheFollowingDate()
    {
        var cut = RenderAs(Roles.Assistant);

        cut.Find("[aria-label='Día siguiente']").Click();

        Assert.Equal(FakeSchedulingApi.Monday.AddDays(1), _api.AgendaRequests[^1]);
        Assert.Equal("Martes, 15 de diciembre de 2026", cut.Find(".agenda-date").TextContent);
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<AgendaPage> cut, string text)
        => cut.FindAll("button").First(b => b.TextContent.Trim() == text);

    [Theory]
    [InlineData(Roles.Assistant, 1)]
    [InlineData(Roles.Receptionist, 0)]
    public void PanelOfAVisitInTreatment_LinksToTheNote_ForClinicalRoles(string role, int links)
    {
        var camila = _api.Agenda.Appointments[0] with { Status = "InTreatment" };
        _api.Agenda = _api.Agenda with { Appointments = [camila, .. _api.Agenda.Appointments.Skip(1)] };
        var cut = RenderAs(role);

        cut.InvokeAsync(() => cut.FindAll(".slot.appointment").First(e => e.TextContent.Contains("Camila Vargas", StringComparison.Ordinal)).Click());

        Assert.Equal(links, cut.FindAll($"a.note-link[href='atencion/{camila.Id}']").Count);
    }

    [Theory]
    [InlineData(Roles.Receptionist, 1)]
    [InlineData(Roles.Admin, 1)]
    [InlineData(Roles.Dentist, 0)]
    public void PanelOfAVisitPendingPayment_LinksToThePayment_ForCashierRoles(string role, int links)
    {
        var camila = _api.Agenda.Appointments[0] with { Status = "PendingPayment" };
        _api.Agenda = _api.Agenda with { Appointments = [camila, .. _api.Agenda.Appointments.Skip(1)] };
        var cut = RenderAs(role, FakeSchedulingApi.Carlos);

        cut.InvokeAsync(() => cut.FindAll(".slot.appointment").First(e => e.TextContent.Contains("Camila Vargas", StringComparison.Ordinal)).Click());

        var href = $"caja/cobrar/{camila.PatientId}?cita={camila.Id}&sede={FakeSchedulingApi.BranchId}";
        Assert.Equal(links, cut.FindAll("a.note-link").Count(a => a.GetAttribute("href") == href));
    }
}
