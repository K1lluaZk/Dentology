using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Clinical;

/// <summary>Sprint 6 acceptance: no PendingPayment without a closed note; corrections only as addenda.</summary>
public class ClinicalNoteTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Dentist = Guid.NewGuid();
    private static readonly Procedure Resin = new("res-01 ", " Restauración con resina ", 3500m);
    private static readonly ClinicalNoteContent Done = new(" Dolor ", "", "Resina en 46");

    private static Appointment InTreatment()
    {
        var appointment = new Appointment(1, Guid.NewGuid(), Guid.NewGuid(), Dentist, Guid.NewGuid(), Start, Start.AddHours(1), "Dolor");
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start.AddMinutes(5));
        return appointment;
    }

    [Fact]
    public void Start_TakesTheAppointmentsPatientAndDentist()
    {
        var appointment = InTreatment();

        var note = ClinicalNote.Start(appointment);

        Assert.Equal(appointment.Id, note.AppointmentId);
        Assert.Equal(appointment.PatientId, note.PatientId);
        Assert.Equal(Dentist, note.DentistId);
        Assert.Equal(ClinicalNoteStatus.Draft, note.Status);
        Assert.Equal(0, note.Version);
    }

    [Fact]
    public void Start_BeforeTreatment_IsRefused()
    {
        var appointment = new Appointment(1, Guid.NewGuid(), Guid.NewGuid(), Dentist, null, Start, Start.AddHours(1), null);

        Assert.Throws<InvalidOperationException>(() => ClinicalNote.Start(appointment));
    }

    [Fact]
    public void SaveDraft_TrimsBlanksAndCopiesTheCatalogPrice()
    {
        var note = ClinicalNote.Start(InTreatment());

        note.SaveDraft(Done, [new NoteProcedure(Resin, Guid.Empty, 46, ToothSurfaces.None, 2)], noCharge: false);

        Assert.Equal("Dolor", note.Reason);
        Assert.Null(note.Findings);
        var line = Assert.Single(note.Procedures);
        Assert.Equal("RES-01", line.Code);
        Assert.Equal("Restauración con resina", line.Name);
        Assert.Equal(3500m, line.UnitPrice);
        Assert.Equal(7000m, note.Total);
        Assert.Equal(1, note.Version);
    }

    [Fact]
    public void SaveDraft_ReplacesTheProcedures_AndBumpsTheVersion()
    {
        var note = ClinicalNote.Start(InTreatment());
        note.SaveDraft(Done, [new NoteProcedure(Resin, Guid.Empty, 46, ToothSurfaces.None, 1), new NoteProcedure(Resin, Guid.Empty, 36, ToothSurfaces.None, 1)], noCharge: false);

        note.SaveDraft(Done, [new NoteProcedure(Resin, Guid.Empty, 36, ToothSurfaces.None, 1)], noCharge: false);

        Assert.Equal(36, Assert.Single(note.Procedures).Tooth);
        Assert.Equal(2, note.Version);
    }

    [Fact]
    public void ALaterPriceChange_DoesNotAlterTheNote()
    {
        var procedure = new Procedure("EXO-01", "Extracción", 2500m);
        var note = ClinicalNote.Start(InTreatment());
        note.SaveDraft(Done, [new NoteProcedure(procedure, Guid.Empty, 48, ToothSurfaces.None, 1)], noCharge: false);

        procedure.Update("EXO-01", "Extracción", 3000m, isActive: true, ProcedureCategory.Other, ChargeUnit.General);

        Assert.Equal(2500m, note.Total);
    }

    [Fact]
    public void NoCharge_WithProcedures_IsRefused()
        => Assert.Throws<InvalidOperationException>(
            () => ClinicalNote.Start(InTreatment()).SaveDraft(Done, [new NoteProcedure(Resin, Guid.Empty, null, ToothSurfaces.None, 1)], noCharge: true));

    [Fact]
    public void Close_SendsTheAppointmentToBilling()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(Done, [new NoteProcedure(Resin, Guid.Empty, 46, ToothSurfaces.None, 1)], noCharge: false);

        var history = note.Close(appointment, Dentist, Start.AddHours(1));

        Assert.True(note.IsClosed);
        Assert.Equal(Start.AddHours(1), note.ClosedAt);
        Assert.Equal(Dentist, note.ClosedBy);
        Assert.Equal(AppointmentStatus.PendingPayment, appointment.Status);
        Assert.Equal(AppointmentStatus.InTreatment, history.FromStatus);
        Assert.Equal(AppointmentStatus.PendingPayment, history.ToStatus);
    }

    [Fact]
    public void Close_WithNoChargeAndNoProcedures_IsAllowed()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(Done, [], noCharge: true);

        note.Close(appointment, Dentist, Start.AddHours(1));

        Assert.Equal(AppointmentStatus.PendingPayment, appointment.Status);
    }

    [Fact]
    public void Close_WithoutProceduresOrNoCharge_IsRefused()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(Done, [], noCharge: false);

        Assert.Throws<InvalidOperationException>(() => note.Close(appointment, Dentist, Start.AddHours(1)));
        Assert.False(note.IsClosed);
        Assert.Equal(AppointmentStatus.InTreatment, appointment.Status);
    }

    [Fact]
    public void Close_WithoutWhatWasDone_IsRefused()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(new ClinicalNoteContent("Dolor", null, " "), [], noCharge: true);

        Assert.Throws<InvalidOperationException>(() => note.Close(appointment, Dentist, Start.AddHours(1)));
    }

    [Fact]
    public void Close_ForAnotherAppointment_IsRefused()
    {
        var note = ClinicalNote.Start(InTreatment());
        note.SaveDraft(Done, [], noCharge: true);

        Assert.Throws<ArgumentException>(() => note.Close(InTreatment(), Dentist, Start.AddHours(1)));
    }

    [Fact]
    public void AClosedNote_IsNotEditedAgain()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(Done, [], noCharge: true);
        note.Close(appointment, Dentist, Start.AddHours(1));

        Assert.Throws<InvalidOperationException>(() => note.SaveDraft(Done, [], noCharge: true));
        Assert.Throws<InvalidOperationException>(() => note.Close(appointment, Dentist, Start.AddHours(2)));
    }

    [Fact]
    public void Addenda_OnlyAfterClosing_KeepTheirTime()
    {
        var appointment = InTreatment();
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(Done, [], noCharge: true);
        Assert.Throws<InvalidOperationException>(() => note.AddAddendum("Corrección", Start.AddHours(1)));

        note.Close(appointment, Dentist, Start.AddHours(1));
        var addendum = note.AddAddendum("  La pieza era la 47.  ", Start.AddHours(3));

        Assert.Equal("La pieza era la 47.", addendum.Text);
        Assert.Equal(Start.AddHours(3), addendum.AddedAt);
        Assert.Equal(note.Id, addendum.ClinicalNoteId);
        Assert.Same(addendum, Assert.Single(note.Addenda));
        Assert.Equal("Resina en 46", note.TreatmentDone);
    }

    [Fact]
    public void InactiveProcedures_CannotBeAdded()
    {
        var old = new Procedure("OLD-01", "Antiguo", 100m);
        old.Update("OLD-01", "Antiguo", 100m, isActive: false, ProcedureCategory.Other, ChargeUnit.General);

        Assert.Throws<ArgumentException>(() => new NoteProcedure(old, Guid.Empty, null, ToothSurfaces.None, 1));
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(18, true)]
    [InlineData(48, true)]
    [InlineData(55, true)]
    [InlineData(85, true)]
    [InlineData(19, false)]
    [InlineData(10, false)]
    [InlineData(56, false)]
    [InlineData(90, false)]
    [InlineData(9, false)]
    public void Teeth_UseFdiNumbers(int number, bool valid) => Assert.Equal(valid, Tooth.IsValidFdi(number));

    [Fact]
    public void NoteLines_RefuseTeethOutsideFdi()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new NoteProcedure(Resin, Guid.Empty, 19, ToothSurfaces.None, 1));

    [Theory]
    [InlineData(-1)]
    [InlineData(1.005)]
    public void Procedures_RefuseNegativeOrSubCentPrices(double price)
        => Assert.ThrowsAny<ArgumentException>(() => new Procedure("X-1", "X", (decimal)price));
}
