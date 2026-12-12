using System.Net;
using Bunit;
using Dentology.Client.Features.Clinical;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

public class ProcedureCatalogCardTests : SpanishTestContext
{
    private readonly FakeClinicalApi _api = new();

    public ProcedureCatalogCardTests() => Services.AddSingleton<IClinicalApi>(_api);

    [Fact]
    public void ListsTheWholeCatalog_WithPrices()
    {
        var cut = Render<ProcedureCatalogCard>();

        var rows = cut.FindAll("tbody tr");
        Assert.Equal(3, rows.Count);
        Assert.Contains("OLD-01", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Inactivo", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("RD$ 3,500.00", rows[2].TextContent, StringComparison.Ordinal);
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
}
