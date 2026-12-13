using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Clinical;

/// <summary>Sprint 9: categories, charge per tooth or surface, branch prices; price changes never reach saved lines.</summary>
public class ProcedureCatalogTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Main = Guid.NewGuid();
    private static readonly Guid North = Guid.NewGuid();

    private static Procedure Filling() => new("RES-01", "Resina", 1800m, ProcedureCategory.Restorative, ChargeUnit.PerSurface);

    private static Procedure Extraction() => new("EXO-01", "Extracción", 2500m, ProcedureCategory.OralSurgery, ChargeUnit.PerTooth);

    private static Procedure Consultation() => new("CON-01", "Consulta", 1500m, ProcedureCategory.Diagnostic, ChargeUnit.General);

    [Theory]
    [InlineData("MOD", "MOD")]
    [InlineData("dom", "MOD")]
    [InlineData("O", "O")]
    [InlineData("I", "O")]
    [InlineData("B", "V")]
    [InlineData("P", "L")]
    [InlineData("m, o-d / v l", "MODVL")]
    public void Surfaces_ReadInAnyOrder_AndWriteInTheFixedOrder(string text, string expected)
    {
        Assert.True(ToothSurfaceCodes.TryParse(text, out var surfaces));
        Assert.Equal(expected, ToothSurfaceCodes.Format(surfaces));
        Assert.Equal(expected.Length, ToothSurfaceCodes.Count(surfaces));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("X")]
    [InlineData("MM")]
    [InlineData("OI")]
    [InlineData("M1")]
    public void Surfaces_RefuseUnknownOrRepeatedLetters(string? text)
    {
        Assert.False(ToothSurfaceCodes.TryParse(text, out var surfaces));
        Assert.Equal(ToothSurfaces.None, surfaces);
    }

    [Fact]
    public void New_KeepsCategoryAndUnit()
    {
        var procedure = Filling();

        Assert.Equal((ProcedureCategory.Restorative, ChargeUnit.PerSurface), (procedure.Category, procedure.ChargeUnit));
        Assert.Equal((ProcedureCategory.Other, ChargeUnit.General), (new Procedure("X-1", "X", 1m).Category, new Procedure("X-1", "X", 1m).ChargeUnit));
    }

    [Fact]
    public void Update_RefusesUnknownCategoryOrUnit()
    {
        var procedure = Consultation();

        Assert.Throws<ArgumentOutOfRangeException>(() => procedure.Update("CON-01", "Consulta", 1m, true, (ProcedureCategory)99, ChargeUnit.General));
        Assert.Throws<ArgumentOutOfRangeException>(() => procedure.Update("CON-01", "Consulta", 1m, true, ProcedureCategory.Other, (ChargeUnit)99));
    }

    [Fact]
    public void BranchPrice_OverridesTheBasePrice_OnlyAtThatBranch()
    {
        var procedure = Filling();

        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [North] = 2000m });

        Assert.Equal(2000m, procedure.PriceAt(North));
        Assert.Equal(1800m, procedure.PriceAt(Main));
    }

    [Fact]
    public void BranchPrices_AreReplaced_AndTheBasePriceIsNotStored()
    {
        var procedure = Filling();
        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [North] = 2000m, [Main] = 2100m });

        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [North] = 1800m, [Main] = 1900m });

        Assert.Equal(Main, Assert.Single(procedure.BranchPrices).BranchId);
        Assert.Equal(1800m, procedure.PriceAt(North));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(10_000_001)]
    public void BranchPrices_FollowThePriceRules(double price)
        => Assert.ThrowsAny<ArgumentException>(() => Filling().SetBranchPrices(new Dictionary<Guid, decimal> { [North] = (decimal)price }));

    [Fact]
    public void PerSurfaceLine_ChargesEverySurface_AtTheBranchPrice()
    {
        var procedure = Filling();
        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [North] = 2000m });

        var line = new NoteProcedure(procedure, North, 46, ToothSurfaces.Mesial | ToothSurfaces.Occlusal | ToothSurfaces.Distal, 1);

        Assert.Equal((46, 3, 2000m, 6000m), (line.Tooth, line.Quantity, line.UnitPrice, line.Amount));
        Assert.Equal("MOD", ToothSurfaceCodes.Format(line.Surfaces));
    }

    [Fact]
    public void PerSurfaceLine_NeedsAToothAndSurfaces()
    {
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Filling(), Main, null, ToothSurfaces.Occlusal, 1));
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Filling(), Main, 46, ToothSurfaces.None, 1));
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Filling(), Main, 46, ToothSurfaces.Occlusal, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteProcedure(Filling(), Main, 46, (ToothSurfaces)64, 1));
    }

    [Fact]
    public void PerToothLine_IsOneTooth_WithoutSurfaces()
    {
        var line = new NoteProcedure(Extraction(), Main, 48, ToothSurfaces.None, 1);

        Assert.Equal((48, 1, 2500m), (line.Tooth, line.Quantity, line.Amount));
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Extraction(), Main, null, ToothSurfaces.None, 1));
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Extraction(), Main, 48, ToothSurfaces.None, 2));
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Extraction(), Main, 48, ToothSurfaces.Occlusal, 1));
    }

    [Fact]
    public void GeneralLine_TakesAQuantity_AndAnOptionalTooth_ButNoSurfaces()
    {
        Assert.Equal(3000m, new NoteProcedure(Consultation(), Main, null, ToothSurfaces.None, 2).Amount);
        Assert.Equal(11, new NoteProcedure(Consultation(), Main, 11, ToothSurfaces.None, 1).Tooth);
        Assert.Throws<ArgumentException>(() => new NoteProcedure(Consultation(), Main, 11, ToothSurfaces.Occlusal, 1));
    }

    [Fact]
    public void PriceChanges_DoNotAlterASavedNote_NorItsCharges()
    {
        var appointment = new Appointment(3, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), North, Start, Start.AddHours(1), null);
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start.AddMinutes(5));
        var procedure = Filling();
        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [appointment.BranchId] = 2000m });
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(new ClinicalNoteContent(null, null, "Resina"), [new NoteProcedure(procedure, appointment.BranchId, 46, ToothSurfaces.Occlusal | ToothSurfaces.Distal, 1)], noCharge: false);
        note.Close(appointment, appointment.DentistId!.Value, Start.AddMinutes(40));

        procedure.Update("RES-01", "Resina compuesta", 2500m, true, ProcedureCategory.Restorative, ChargeUnit.PerSurface);
        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [appointment.BranchId] = 2800m });
        var charge = Assert.Single(Charge.ForClosedNote(note, appointment));

        var line = Assert.Single(note.Procedures);
        Assert.Equal(("Resina", 2000m, 4000m), (line.Name, line.UnitPrice, line.Amount));
        Assert.Equal((46, ToothSurfaces.Occlusal | ToothSurfaces.Distal, 2, 4000m), (charge.Tooth, charge.Surfaces, charge.Quantity, charge.Amount));
    }
}
