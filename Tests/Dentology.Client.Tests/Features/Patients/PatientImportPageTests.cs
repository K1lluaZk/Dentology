using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientImportPageTests : SpanishTestContext
{
    private readonly FakeImportApi _api = new();

    public PatientImportPageTests()
    {
        Services.AddSingleton<IPatientImportApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
        AddAuthorization().SetAuthorized("Admin").SetRoles(Roles.Admin);
    }

    private sealed class FakeImportApi : IPatientImportApi
    {
        public PatientImportPreviewDto Preview { get; set; } = new(
            "pacientes.xlsx",
            [new("Nombre", PatientImportFields.FirstName), new("Apellidos", PatientImportFields.LastName), new("Teléfono", PatientImportFields.Phone), new("Notas", null)],
            1,
            1,
            1,
            [
                new(2, "Camila Vargas", "40223456781", "809-555-0101", null, null, ImportRowStatus.Ready, [], null),
                new(3, "Ana Gil", null, "555", null, null, ImportRowStatus.Error, [PatientErrorCodes.InvalidPhone], null),
                new(4, "Luis Peña", null, "8295550102", null, null, ImportRowStatus.Duplicate, [], "HC-0009"),
            ]);

        public ApiError? PreviewError { get; set; }

        public List<(byte[] Content, string FileName)> Previews { get; } = [];

        public List<(byte[] Content, string FileName)> Imports { get; } = [];

        public Task<ApiResult<PatientImportPreviewDto>> PreviewAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
        {
            Previews.Add((content, fileName));
            return Task.FromResult(PreviewError is { } error ? ApiResult.Fail<PatientImportPreviewDto>(error) : ApiResult.Ok(Preview));
        }

        public Task<ApiResult<PatientImportResultDto>> ImportAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
        {
            Imports.Add((content, fileName));
            return Task.FromResult(ApiResult.Ok(new PatientImportResultDto(1, 2, "HC-0041", "HC-0041")));
        }
    }

    private IRenderedComponent<PatientImportPage> Pick(string fileName = "pacientes.xlsx")
    {
        var cut = Render<PatientImportPage>();
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary("datos"u8.ToArray(), fileName));
        return cut;
    }

    [Fact]
    public void PickingAFile_ShowsTheCheck_StartingWithTheErrors()
    {
        var cut = Pick();

        var (content, name) = Assert.Single(_api.Previews);
        Assert.Equal(("datos", "pacientes.xlsx"), (Encoding.UTF8.GetString(content), name));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".kpi").Count));
        var row = Assert.Single(cut.FindAll(".import-rows tbody tr"));
        Assert.Contains("Teléfono inválido o vacío", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("Se ignora", cut.Find(".import-columns li.ignored").TextContent, StringComparison.Ordinal);
        Assert.Equal("Importar 1 pacientes", cut.Find(".confirm-card .btn-primary").TextContent.Trim());
    }

    [Fact]
    public void TheFilters_ShowDuplicatesAndAllRows()
    {
        var cut = Pick();

        cut.InvokeAsync(() => cut.FindAll(".filters button").Single(b => b.TextContent == "Ya existen").Click());
        Assert.Contains("Ya existe como HC-0009", cut.Find(".import-rows tbody tr").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.FindAll(".filters button").Single(b => b.TextContent == "Todas").Click());
        Assert.Equal(3, cut.FindAll(".import-rows tbody tr").Count);
    }

    [Fact]
    public void Importing_SendsTheSameFile_AndShowsTheRecordNumbers()
    {
        var cut = Pick();

        cut.InvokeAsync(() => cut.Find(".confirm-card .btn-primary").Click());

        Assert.Equal("pacientes.xlsx", Assert.Single(_api.Imports).FileName);
        cut.WaitForAssertion(() => Assert.Contains("Se importaron 1 pacientes", cut.Find(".import-done").TextContent, StringComparison.Ordinal));
        Assert.Contains("HC-0041 a HC-0041", cut.Find(".import-done").TextContent, StringComparison.Ordinal);
        Assert.Contains("Se omitieron 2 filas", cut.Find(".import-done").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingReady_CannotBeImported()
    {
        _api.Preview = _api.Preview with { ReadyCount = 0 };

        var cut = Pick();

        Assert.True(cut.Find(".confirm-card .btn-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void AFileWithoutTheNeededColumns_IsExplained()
    {
        _api.PreviewError = new ApiError(HttpStatusCode.BadRequest, PatientImportErrorCodes.MissingColumns, new Dictionary<string, JsonElement>());

        var cut = Pick();

        Assert.Contains("Faltan columnas obligatorias", cut.Find(".alert-error").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".kpi"));
    }

    [Fact]
    public void TheTemplate_IsASpanishCsv()
    {
        var cut = Render<PatientImportPage>();

        cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent == "Descargar plantilla").Click());

        var call = JSInterop.VerifyInvoke(BrowserFiles.SaveFunction);
        Assert.Equal(("plantilla-pacientes.csv", "text/csv"), (call.Arguments[0], call.Arguments[1]));
        Assert.StartsWith("﻿Nombre;Apellidos;Cédula", Encoding.UTF8.GetString((byte[])call.Arguments[2]!), StringComparison.Ordinal);
    }
}
