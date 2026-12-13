using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

public class ClinicalEvolutionCardTests : SpanishTestContext
{
    private readonly FakeClinicalApi _api = new();

    public ClinicalEvolutionCardTests() => Services.AddSingleton<IClinicalApi>(_api);

    [Fact]
    public void ListsEachVisit_WithItsProcedures()
    {
        var patientId = Guid.NewGuid();
        var appointmentId = Guid.NewGuid();
        _api.PatientNotes.Add(FakeClinicalApi.EmptyDraft(appointmentId, patientId, Guid.NewGuid(), new DateTime(2026, 12, 14, 10, 0, 0)) with
        {
            Id = Guid.NewGuid(),
            Status = "Closed",
            TreatmentDone = "Resina en 46",
            Procedures =
            [
                new NoteProcedureDto(FakeClinicalApi.Resin.Id, "RES-01", "Restauración con resina", 46, null, 2, 3500m, 7000m),
                new NoteProcedureDto(FakeClinicalApi.Filling.Id, "RES-02", "Resina por superficie", 36, "MOD", 3, 1800m, 5400m),
            ],
            Addenda = [new ClinicalNoteAddendumDto(Guid.NewGuid(), "Corrección", DateTime.Today, "Dra. Ana Gómez")],
        });

        var cut = Render<ClinicalEvolutionCard>(p => p.Add(x => x.PatientId, patientId));

        var visit = Assert.Single(cut.FindAll(".visits li"));
        Assert.Contains("14 dic 2026 · CT-0001", visit.TextContent, StringComparison.Ordinal);
        Assert.Contains("Cerrada", visit.TextContent, StringComparison.Ordinal);
        Assert.Contains("Restauración con resina (46) ×2 · Resina por superficie (36 · MOD)", visit.TextContent, StringComparison.Ordinal);
        Assert.Contains("1 adenda(s)", visit.TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll($"a[href='atencion/{appointmentId}']"));
    }

    [Fact]
    public void NoNotes_SaysSo()
    {
        var cut = Render<ClinicalEvolutionCard>(p => p.Add(x => x.PatientId, Guid.NewGuid()));

        Assert.Contains("Todavía no hay notas clínicas.", cut.Markup, StringComparison.Ordinal);
    }
}
