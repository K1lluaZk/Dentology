using System.Net;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class MedicalHistoryFormPageTests : SpanishTestContext
{
    private readonly FakePatientsApi _patients = new();
    private readonly FakeMedicalRecordsApi _records = new();
    private readonly Guid _patientId = Guid.NewGuid();

    public MedicalHistoryFormPageTests()
    {
        Services.AddSingleton<IPatientsApi>(_patients);
        Services.AddSingleton<IMedicalRecordsApi>(_records);
        _patients.Records[_patientId] = new PatientDto(_patientId, "HC-0001", "Camila", "Vargas", "Camila Vargas", null, null, null,
            "Female", "809-555-0118", null, null, null, null, DateTime.UtcNow);
        AddAuthorization().SetAuthorized("Dr. Carlos Méndez").SetRoles(Roles.Dentist);
    }

    private IRenderedComponent<MedicalHistoryFormPage> RenderForm()
        => Render<MedicalHistoryFormPage>(p => p.Add(x => x.Id, _patientId));

    [Fact]
    public void FirstTime_StartsEmpty_AndSavesVersionZeroAsBase()
    {
        var cut = RenderForm();
        Assert.Contains("Camila Vargas", cut.Markup, StringComparison.Ordinal);

        cut.FindAll("textarea")[2].Change("Penicilina");
        cut.Find("select").Change("true");
        cut.Find("form").Submit();

        Assert.Equal(0, _records.LastSavedHistory!.BaseVersion);
        Assert.Equal("Penicilina", _records.LastSavedHistory.Allergies);
        Assert.True(_records.LastSavedHistory.IsPregnant);
        Assert.EndsWith($"/pacientes/{_patientId}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void Edit_PrefillsTheCurrentVersion_AndSendsItAsBase()
    {
        _records.History.Add(FakeMedicalRecordsApi.Version(1, "Aspirina"));
        _records.History.Add(FakeMedicalRecordsApi.Version(2, "Warfarina 5 mg"));

        var cut = RenderForm();

        Assert.Equal("Warfarina 5 mg", cut.FindAll("textarea")[1].GetAttribute("value"));
        Assert.Equal("false", cut.Find("select").GetAttribute("value"));
        cut.FindAll("textarea")[1].Change("Ninguno");
        cut.Find("form").Submit();

        Assert.Equal(2, _records.LastSavedHistory!.BaseVersion);
        Assert.Equal("Ninguno", _records.LastSavedHistory.Medications);
        Assert.False(_records.LastSavedHistory.IsPregnant);
    }

    [Fact]
    public void SomeoneSavedFirst_OffersToReload()
    {
        _records.History.Add(FakeMedicalRecordsApi.Version(1, "Aspirina"));
        _records.SaveError = FakePatientsApi.Error(HttpStatusCode.Conflict, MedicalRecordErrorCodes.MedicalHistoryOutdated);
        var cut = RenderForm();

        cut.Find("form").Submit();

        Assert.StartsWith("Alguien guardó otra versión mientras editabas.", cut.Find("[role=alert]").TextContent.Trim(), StringComparison.Ordinal);

        _records.SaveError = null;
        _records.History.Add(FakeMedicalRecordsApi.Version(2, "Ninguno"));
        cut.Find(".reload").Click();

        Assert.Equal("Ninguno", cut.FindAll("textarea")[1].GetAttribute("value"));
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void UnknownPatient_SaysItDoesNotExist()
    {
        var cut = Render<MedicalHistoryFormPage>(p => p.Add(x => x.Id, Guid.NewGuid()));

        Assert.Equal("Este paciente no existe o no pertenece a tu clínica.", cut.Find("[role=alert]").TextContent);
        Assert.Empty(cut.FindAll("form"));
    }
}
