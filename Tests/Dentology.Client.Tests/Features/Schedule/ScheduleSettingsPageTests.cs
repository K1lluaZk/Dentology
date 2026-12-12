using System.Net;
using System.Text.Json;
using Bunit;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Schedule;

public class ScheduleSettingsPageTests : SpanishTestContext
{
    private readonly FakeSchedulingApi _api = new();

    private readonly Clinical.FakeClinicalApi _clinical = new();

    public ScheduleSettingsPageTests()
    {
        Services.AddSingleton<ISchedulingApi>(_api);
        Services.AddSingleton<Dentology.Client.Features.Clinical.IClinicalApi>(_clinical);
        AddAuthorization().SetAuthorized("María").SetRoles(Roles.Admin);
    }

    [Fact]
    public void ListsChairs_AndAddsOne()
    {
        var cut = Render<ScheduleSettingsPage>();

        Assert.Equal(2, cut.FindAll(".chairs tbody tr").Count);
        cut.Find(".add-chair input").Change("Sillón 03");
        cut.Find(".add-chair").Submit();

        var saved = Assert.Single(_api.SavedChairs);
        Assert.Equal("Sillón 03", saved.Name);
        Assert.Equal(3, saved.SortOrder);
        Assert.Equal(3, cut.FindAll(".chairs tbody tr").Count);
    }

    [Fact]
    public void AddingAChairWithoutName_IsRefused()
    {
        var cut = Render<ScheduleSettingsPage>();

        cut.Find(".add-chair").Submit();

        Assert.Equal("Escribe el nombre del sillón.", cut.Find(".alert-error").TextContent);
        Assert.Empty(_api.SavedChairs);
    }

    [Fact]
    public void SavesTheDentistsWeek()
    {
        var cut = Render<ScheduleSettingsPage>();

        Assert.Equal("Sin horario: se puede agendar a cualquier hora.", cut.Find(".periods + .muted").TextContent);
        cut.FindAll(".form-buttons button")[0].Click();
        cut.FindAll(".form-buttons button")[0].Click();
        cut.FindAll(".form-buttons button")[1].Click();

        var (dentistId, request) = Assert.Single(_api.SavedHours);
        Assert.Equal(FakeSchedulingApi.Carlos, dentistId);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday], request.Periods.Select(p => p.DayOfWeek));
        Assert.All(request.Periods, p => Assert.Equal(new TimeOnly(8, 0), p.Start));
        Assert.Equal("Horario guardado.", cut.Find(".alert-success").TextContent);
    }

    [Fact]
    public void OverlappingHours_ShowTheApiMessage()
    {
        _api.SaveHoursError = new ApiError(HttpStatusCode.BadRequest, "working_periods_overlap", new Dictionary<string, JsonElement>());
        var cut = Render<ScheduleSettingsPage>();

        cut.FindAll(".form-buttons button")[0].Click();
        cut.FindAll(".form-buttons button")[1].Click();

        Assert.Equal("Los horarios de trabajo se solapan en un mismo día.", cut.Find(".alert-error").TextContent);
    }
}
