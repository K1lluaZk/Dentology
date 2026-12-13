using System.Net;
using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Clinical;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

public class ProcedureCatalogCardTests : SpanishTestContext
{
    private readonly FakeClinicalApi _api = new();

    public ProcedureCatalogCardTests() => Services.AddSingleton<IClinicalApi>(_api);

    private static readonly BranchDto Main = new(FakeClinicalApi.MainBranch, "Sede Central", null, null, "America/Santo_Domingo");
    private static readonly BranchDto North = new(FakeClinicalApi.NorthBranch, "Sede Norte", null, null, "America/Santo_Domingo");

    [Fact]
    public void ListsTheWholeCatalog_ByCategory_WithUnitsAndPrices()
    {
        _api.WithChargeUnits();
        var cut = Render<ProcedureCatalogCard>(p => p.Add(x => x.Branches, [Main, North]));

        var rows = cut.FindAll("tbody tr").Select(r => r.TextContent).ToList();
        Assert.Equal(5, rows.Count);
        Assert.Contains("PRO-01", rows[0], StringComparison.Ordinal);
        Assert.Contains("Prevención", rows[0], StringComparison.Ordinal);
        Assert.Contains("RES-01", rows[1], StringComparison.Ordinal);
        Assert.Contains("RD$ 3,500.00", rows[1], StringComparison.Ordinal);
        Assert.Contains("RES-02", rows[2], StringComparison.Ordinal);
        Assert.Contains("Por superficie", rows[2], StringComparison.Ordinal);
        Assert.Contains("Otro precio en 1 de 2 sedes", rows[2], StringComparison.Ordinal);
        Assert.Contains("EXO-01", rows[3], StringComparison.Ordinal);
        Assert.Contains("Cirugía oral", rows[3], StringComparison.Ordinal);
        Assert.Contains("OLD-01", rows[4], StringComparison.Ordinal);
        Assert.Contains("Inactivo", rows[4], StringComparison.Ordinal);
    }

    [Fact]
    public void SearchAndCategory_FilterTheList()
    {
        _api.WithChargeUnits();
        var cut = Render<ProcedureCatalogCard>();

        cut.InvokeAsync(() => cut.Find(".catalog-filters input").Input("extraccion"));
        Assert.Contains("EXO-01", Assert.Single(cut.FindAll("tbody tr")).TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".catalog-filters input").Input(string.Empty));
        cut.InvokeAsync(() => cut.Find(".catalog-filters select").Change("Restorative"));
        Assert.Equal(2, cut.FindAll("tbody tr").Count);

        cut.InvokeAsync(() => cut.Find(".catalog-filters input").Input("zzz"));
        Assert.Equal("Ningún procedimiento coincide con la búsqueda.", cut.Find(".catalog > p.muted:last-child").TextContent);
    }

    [Fact]
    public void NewProcedure_SendsCategoryAndUnit()
    {
        var cut = Render<ProcedureCatalogCard>();
        cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent == "+ Nuevo procedimiento").Click());

        cut.InvokeAsync(() => cut.Find(".catalog-form input.code-input").Change("exo-02"));
        cut.InvokeAsync(() => cut.FindAll(".catalog-form input")[1].Change("Extracción de cordal"));
        cut.InvokeAsync(() => cut.FindAll(".catalog-form select")[0].Change("OralSurgery"));
        cut.InvokeAsync(() => cut.FindAll(".catalog-form select")[1].Change("PerTooth"));
        cut.InvokeAsync(() => cut.Find(".catalog-form input.price-input").Change("6000"));

        Assert.Contains("Cada línea lleva una pieza dental", cut.Find(".catalog-form").TextContent, StringComparison.Ordinal);
        Assert.Contains("por pieza", cut.Find(".catalog-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".branch-prices"));
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        var request = Assert.Single(_api.SavedProcedures).Request;
        Assert.Equal(("OralSurgery", "PerTooth", 6000m), (request.Category, request.ChargeUnit, request.Price));
        Assert.Empty(request.BranchPrices);
    }

    [Fact]
    public void BranchPrices_StartFromTheSavedOnes_AndOnlyDifferencesAreSent()
    {
        _api.WithChargeUnits();
        var cut = Render<ProcedureCatalogCard>(p => p.Add(x => x.Branches, [Main, North]));
        cut.InvokeAsync(() => cut.Find("button[aria-label='Editar RES-02']").Click());

        var inputs = cut.FindAll(".branch-price input");
        Assert.Equal(["Sede Central", "Sede Norte"], cut.FindAll(".branch-price span").Select(s => s.TextContent));
        Assert.Equal(string.Empty, inputs[0].GetAttribute("value") ?? string.Empty);
        Assert.Equal("2000", inputs[1].GetAttribute("value"));
        Assert.Equal("1,800.00", inputs[0].GetAttribute("placeholder"));

        cut.InvokeAsync(() => cut.FindAll(".branch-price input")[0].Change("1800"));
        cut.InvokeAsync(() => cut.FindAll(".branch-price input")[1].Change("2100"));
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        var price = Assert.Single(Assert.Single(_api.SavedProcedures).Request.BranchPrices);
        Assert.Equal((FakeClinicalApi.NorthBranch, 2100m), (price.BranchId, price.Price));
    }

    [Fact]
    public void ABadBranchPrice_IsNotSent()
    {
        var cut = Render<ProcedureCatalogCard>(p => p.Add(x => x.Branches, [Main, North]));
        cut.InvokeAsync(() => cut.Find("button[aria-label='Editar RES-01']").Click());

        cut.InvokeAsync(() => cut.FindAll(".branch-price input")[1].Change("12.345"));
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        Assert.Contains("Revisa los precios por sede", cut.Find(".branch-error").TextContent, StringComparison.Ordinal);
        Assert.Empty(_api.SavedProcedures);
    }

    [Fact]
    public void NewProcedure_IsValidated_ThenSaved()
    {
        var cut = Render<ProcedureCatalogCard>();

        cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent == "+ Nuevo procedimiento").Click());
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());
        Assert.Contains("Escribe un código", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Escribe el nombre del procedimiento.", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(_api.SavedProcedures);

        cut.InvokeAsync(() => cut.Find(".catalog-form input.code-input").Change("end-01"));
        cut.InvokeAsync(() => cut.FindAll(".catalog-form input")[1].Change("Endodoncia"));
        cut.InvokeAsync(() => cut.Find(".catalog-form input.price-input").Change("9000.5"));
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        var (id, request) = Assert.Single(_api.SavedProcedures);
        Assert.Null(id);
        Assert.Equal(9000.5m, request.Price);
        Assert.Equal(4, cut.FindAll("tbody tr").Count);
        Assert.Equal("Procedimiento guardado.", cut.Find(".alert-success").TextContent);
    }

    [Fact]
    public void Editing_SendsTheId_AndShowsADuplicateCode()
    {
        var cut = Render<ProcedureCatalogCard>();
        _api.Error = FakeClinicalApi.Problem(HttpStatusCode.Conflict, "procedure_code_taken");

        cut.InvokeAsync(() => cut.Find("button[aria-label='Editar RES-01']").Click());
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        Assert.Equal(FakeClinicalApi.Resin.Id, Assert.Single(_api.SavedProcedures).Id);
        Assert.Equal("Ya existe un procedimiento con ese código.", cut.Find(".alert-error").TextContent);
    }

    [Fact]
    public void AProcedure_NamesTheFindingsItTreats()
    {
        _api.Procedures[1] = FakeClinicalApi.Resin with { SuggestedFor = [ToothConditionNames.Caries] };
        var cut = Render<ProcedureCatalogCard>();
        Assert.Contains("Trata: caries", cut.FindAll("tbody tr")[1].TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find("button[aria-label='Editar RES-01']").Click());
        var boxes = cut.FindAll(".suggested-for input");
        Assert.Equal(9, boxes.Count);
        Assert.True(boxes[0].HasAttribute("checked"));
        cut.InvokeAsync(() => cut.FindAll(".suggested-for input")[1].Change(true));
        cut.InvokeAsync(() => cut.Find(".catalog-form").Submit());

        Assert.Equal([ToothConditionNames.Caries, ToothConditionNames.Filling], Assert.Single(_api.SavedProcedures).Request.SuggestedFor);
    }
}
