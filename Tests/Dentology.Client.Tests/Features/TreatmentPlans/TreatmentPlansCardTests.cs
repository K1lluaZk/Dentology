using Bunit;
using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Tests.Features.Clinical;
using Dentology.Contracts.Dtos.Treatment;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.TreatmentPlans;

public class TreatmentPlansCardTests : SpanishTestContext
{
    private readonly FakeTreatmentPlansApi _api = new([FakeClinicalApi.Cleaning]);

    public TreatmentPlansCardTests() => Services.AddSingleton<ITreatmentPlansApi>(_api);

    private IRenderedComponent<TreatmentPlansCard> RenderCard(bool canCreate = false)
        => Render<TreatmentPlansCard>(p => p.Add(x => x.PatientId, FakeTreatmentPlansApi.PatientId).Add(x => x.CanCreate, canCreate));

    [Fact]
    public void ListsThePlans_WithStatusAndTotal()
    {
        _api.Seed(new SaveTreatmentPlanRequest
        {
            Title = "Limpieza anual",
            Phases = [new TreatmentPhaseRequest { Items = [new TreatmentPlanItemRequest { ProcedureId = FakeClinicalApi.Cleaning.Id }] }],
        }, TreatmentPlanStatuses.Approved);

        var cut = RenderCard();

        var item = cut.Find(".plan-list li");
        Assert.Contains("PT-00001", item.TextContent, StringComparison.Ordinal);
        Assert.Contains("Limpieza anual", item.TextContent, StringComparison.Ordinal);
        Assert.Equal("Aprobado", item.QuerySelector(".status-badge")!.TextContent);
        Assert.Contains("1 procedimientos · RD$ 2,500.00", item.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a.new-plan"));
    }

    [Fact]
    public void Empty_SaysSo_AndDentistsCanStartOne()
    {
        var cut = RenderCard(canCreate: true);

        Assert.Equal("Sin planes de tratamiento.", cut.Find("p.muted").TextContent);
        Assert.Equal($"pacientes/{FakeTreatmentPlansApi.PatientId}/planes/nuevo", cut.Find("a.new-plan").GetAttribute("href"));
    }

    [Fact]
    public void AFailedLoad_IsReported()
    {
        _api.ListFails = true;

        var cut = RenderCard();

        Assert.Equal("No se pudieron cargar los planes de tratamiento.", cut.Find("[role=alert]").TextContent);
    }
}
