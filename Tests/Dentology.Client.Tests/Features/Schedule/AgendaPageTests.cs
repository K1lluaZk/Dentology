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

    public AgendaPageTests()
    {
        Services.AddSingleton<ISchedulingApi>(_api);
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
        cut.FindAll(".panel-actions button")[1].Click();

        cut.Find(".panel-form").Submit();
        Assert.Equal("Escribe el motivo de la cancelación.", cut.Find(".form-error").TextContent);
        Assert.Empty(_api.Cancels);

        cut.Find(".panel-form input").Change("El paciente viajó");
        cut.Find(".panel-form").Submit();
        Assert.Equal("El paciente viajó", Assert.Single(_api.Cancels).Request.Reason);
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
}
