using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Tests.Features.Patients;

public class MedicalHistoryCardTests : SpanishTestContext
{
    private readonly Guid _patientId = Guid.NewGuid();

    [Fact]
    public void ShowsTheCurrentVersion_WithAuthor()
    {
        var cut = Render<MedicalHistoryCard>(p => p
            .Add(x => x.PatientId, _patientId)
            .Add(x => x.Versions, [FakeMedicalRecordsApi.Version(2, "Ninguno"), FakeMedicalRecordsApi.Version(1, "Warfarina 5 mg")]));

        Assert.Equal("Versión 2 · actualizada el 10 dic 2026 por Dr. Carlos Méndez", cut.Find(".version-line").TextContent);
        Assert.Contains("Ninguno", cut.Find(".answers").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Warfarina", cut.Find(".answers").TextContent, StringComparison.Ordinal);
        Assert.Equal("Penicilina (urticaria)", cut.Find("dd.important").TextContent);
        Assert.Contains("No", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".edit-history"));
    }

    [Fact]
    public void OlderVersions_OnDemand()
    {
        var cut = Render<MedicalHistoryCard>(p => p
            .Add(x => x.PatientId, _patientId)
            .Add(x => x.Versions, [FakeMedicalRecordsApi.Version(2, "Ninguno"), FakeMedicalRecordsApi.Version(1, "Warfarina 5 mg", author: null)]));

        Assert.Equal("Ver versiones (1)", cut.Find(".toggle-versions").TextContent.Trim());
        cut.Find(".toggle-versions").Click();

        var version = cut.Find("details.version");
        Assert.Equal("Versión 1 · actualizada el 10 dic 2026", version.QuerySelector("summary")!.TextContent);
        Assert.Contains("Warfarina 5 mg", version.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_InvitesTheDentistToRecordIt()
    {
        var cut = Render<MedicalHistoryCard>(p => p
            .Add(x => x.PatientId, _patientId)
            .Add(x => x.Versions, Array.Empty<MedicalHistoryDto>())
            .Add(x => x.CanEdit, true));

        Assert.Contains("Todavía no se ha registrado la anamnesis.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Registrar anamnesis", cut.Find(".edit-history").TextContent);
        Assert.Equal($"pacientes/{_patientId}/anamnesis", cut.Find(".edit-history").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".toggle-versions"));
    }
}
