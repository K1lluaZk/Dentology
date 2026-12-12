using System.Security.Claims;
using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Tests.Features.Schedule;
using Dentology.Contracts.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

public class TreatmentListPageTests : SpanishTestContext
{
    private readonly FakeSchedulingApi _api = new();
    private readonly FakeScheduleLiveUpdates _live = new();

    public TreatmentListPageTests()
    {
        _api.Agenda = FakeSchedulingApi.Day(
            [
                FakeSchedulingApi.Appointment("Camila Vargas", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 10, 60, "InTreatment"),
                FakeSchedulingApi.Appointment("Luis Ramírez", FakeSchedulingApi.Carlos, FakeSchedulingApi.Chair1, 10, 30, "InTreatment"),
                FakeSchedulingApi.Appointment("Ana López", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 8, 30, "PendingPayment"),
                FakeSchedulingApi.Appointment("Pedro Gil", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 12, 30, "Confirmed"),
            ],
            []);
        Services.AddSingleton<ISchedulingApi>(_api);
        Services.AddSingleton<IScheduleLiveUpdates>(_live);
    }

    private IRenderedComponent<TreatmentListPage> RenderAs(string role, Guid userId)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role).SetClaims(new Claim("sub", userId.ToString()));
        return Render<TreatmentListPage>();
    }

    [Fact]
    public void Dentist_SeesOnlyTheirPatients()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Ana);

        var sections = cut.FindAll(".treatment-list");
        var inChair = Assert.Single(sections[0].QuerySelectorAll("tbody tr"));
        Assert.Contains("Camila Vargas", inChair.TextContent, StringComparison.Ordinal);
        Assert.Equal("Abrir nota →", inChair.QuerySelector(".row-action a")!.TextContent);
        var seen = Assert.Single(sections[1].QuerySelectorAll("tbody tr"));
        Assert.Contains("Ana López", seen.TextContent, StringComparison.Ordinal);
        Assert.Contains("Por cobrar", seen.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Pedro Gil", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Assistant_SeesEveryone()
    {
        var cut = RenderAs(Roles.Assistant, Guid.NewGuid());

        Assert.Equal(2, cut.FindAll(".treatment-list")[0].QuerySelectorAll("tbody tr").Length);
    }

    [Fact]
    public void AStatusChange_ReloadsTheList()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Ana);
        var requests = _api.AgendaRequests.Count;

        cut.InvokeAsync(() => _live.PushAsync(new Contracts.Dtos.Scheduling.ScheduleChangedMessage(FakeSchedulingApi.BranchId, FakeSchedulingApi.Monday, null)));

        cut.WaitForAssertion(() => Assert.Equal(requests + 1, _api.AgendaRequests.Count));
    }
}
