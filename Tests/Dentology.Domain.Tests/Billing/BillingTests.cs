using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Billing;

/// <summary>Sprint 7 acceptance: balances and partial payments; the closing matches the payments.</summary>
public class BillingTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Dentist = Guid.NewGuid();
    private static readonly Guid Cashier = Guid.NewGuid();
    private static readonly Procedure Resin = new("RES-01", "Restauración con resina", 3500m);
    private static readonly Procedure Cleaning = new("PRO-01", "Limpieza", 2500m);

    private readonly Appointment _appointment;
    private readonly List<Charge> _charges;
    private readonly CashSession _session;

    public BillingTests()
    {
        _appointment = new Appointment(7, Guid.NewGuid(), Guid.NewGuid(), Dentist, Guid.NewGuid(), Start, Start.AddHours(1), null);
        _appointment.CheckIn(Start);
        _appointment.StartTreatment(Start.AddMinutes(5));
        var note = ClinicalNote.Start(_appointment);
        note.SaveDraft(new ClinicalNoteContent(null, null, "Hecho"), [new NoteProcedure(Resin, Guid.Empty, 46, ToothSurfaces.None, 1), new NoteProcedure(Cleaning, Guid.Empty, null, ToothSurfaces.None, 1)], noCharge: false);
        note.Close(_appointment, Dentist, Start.AddMinutes(40));
        _charges = [.. Charge.ForClosedNote(note, _appointment).OrderBy(c => c.Code, StringComparer.Ordinal)];
        _session = CashSession.Open(_appointment.BranchId, Cashier, 2000m, Start);
    }

    private Charge Cleaning0 => _charges[0];

    private Charge Resin0 => _charges[1];

    private Payment Pay(decimal amount, PaymentMethod method = PaymentMethod.Cash, string? reference = null, params Guid[] chosen)
        => Payment.Record(_session, 1, _charges.Where(c => !c.IsPaid).ToList(), chosen.Length == 0 ? [.. _charges.Select(c => c.Id)] : chosen,
            amount, method, reference, null, Start.AddHours(1));

    [Fact]
    public void ClosedNote_GivesOneChargePerLine_WithTheSnapshot()
    {
        Assert.Equal(2, _charges.Count);
        Assert.Equal(("RES-01", 46, 3500m, 3500m), (Resin0.Code, Resin0.Tooth, Resin0.Amount, Resin0.Balance));
        Assert.All(_charges, c => Assert.Equal((_appointment.Id, _appointment.PatientId, _appointment.BranchId, 7), (c.AppointmentId, c.PatientId, c.BranchId, c.AppointmentNumber)));
        Assert.All(_charges, c => Assert.Equal(Start.AddMinutes(40), c.ChargedAt));
    }

    [Fact]
    public void NoChargeNote_GivesNoCharges()
    {
        var appointment = new Appointment(8, Guid.NewGuid(), Guid.NewGuid(), Dentist, Guid.NewGuid(), Start, Start.AddHours(1), null);
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start);
        var note = ClinicalNote.Start(appointment);
        note.SaveDraft(new ClinicalNoteContent(null, null, "Revisión"), [], noCharge: true);
        note.Close(appointment, Dentist, Start.AddMinutes(10));

        Assert.Empty(Charge.ForClosedNote(note, appointment));
    }

    [Fact]
    public void ADraftNote_IsNotBilled()
    {
        var appointment = new Appointment(9, Guid.NewGuid(), Guid.NewGuid(), Dentist, Guid.NewGuid(), Start, Start.AddHours(1), null);
        appointment.CheckIn(Start);
        appointment.StartTreatment(Start);

        Assert.Throws<InvalidOperationException>(() => Charge.ForClosedNote(ClinicalNote.Start(appointment), appointment));
    }

    [Fact]
    public void FullPayment_ClearsTheBalance()
    {
        var payment = Pay(6000m);

        Assert.All(_charges, c => Assert.True(c.IsPaid));
        Assert.Equal(0m, payment.BalanceAfter);
        Assert.Equal([2500m, 3500m], payment.Allocations.Select(a => a.Amount));
    }

    [Fact]
    public void PartialPayment_PaysOldestFirst_AndLeavesTheRestAsBalance()
    {
        var payment = Pay(4000m);

        Assert.True(Cleaning0.IsPaid);
        Assert.Equal(1500m, Resin0.PaidAmount);
        Assert.Equal(2000m, Resin0.Balance);
        Assert.Equal(2000m, payment.BalanceAfter);
        Assert.Equal([(Cleaning0.Id, 2500m), (Resin0.Id, 1500m)], payment.Allocations.Select(a => (a.ChargeId, a.Amount)));
    }

    [Fact]
    public void SecondPartialPayment_FinishesTheCharge()
    {
        Pay(4000m);

        var second = Payment.Record(_session, 2, [Resin0], [Resin0.Id], 2000m, PaymentMethod.Card, " 123456 ", " resto ", Start.AddDays(1));

        Assert.True(Resin0.IsPaid);
        Assert.Equal(0m, second.BalanceAfter);
        Assert.Equal(("123456", "resto"), (second.Reference, second.Note));
    }

    [Fact]
    public void BalanceAfter_CountsChargesNotChosen()
    {
        var payment = Pay(1000m, chosen: Resin0.Id);

        Assert.Equal(2500m, Resin0.Balance);
        Assert.Equal(2500m, Cleaning0.Balance);
        Assert.Equal(5000m, payment.BalanceAfter);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(6000.01)]
    public void AmountOutsideTheBalance_IsRefused(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pay(amount));
        Assert.All(_charges, c => Assert.Equal(0m, c.PaidAmount));
    }

    [Fact]
    public void MoreThanTheChosenCharges_IsRefused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => Pay(3000m, chosen: Cleaning0.Id));

    [Fact]
    public void CardWithoutReference_IsRefused()
        => Assert.Throws<ArgumentException>(() => Pay(100m, PaymentMethod.Card));

    [Fact]
    public void CashWithReference_IsRefused()
        => Assert.Throws<ArgumentException>(() => Pay(100m, PaymentMethod.Cash, "123"));

    [Fact]
    public void ChargesOfAnotherPatient_AreRefused()
        => Assert.Throws<ArgumentException>(() => Pay(100m, chosen: Guid.NewGuid()));

    [Fact]
    public void AClosedSession_TakesNoPayments()
    {
        _session.Close([], 2000m, null, Cashier, Start.AddHours(2));

        Assert.Throws<InvalidOperationException>(() => Pay(100m));
    }

    [Fact]
    public void Closing_ExpectsFloatPlusCashOnly()
    {
        var cash = Pay(2500m, chosen: Cleaning0.Id);
        var card = Payment.Record(_session, 2, [Resin0], [Resin0.Id], 3500m, PaymentMethod.Card, "A1", null, Start.AddHours(1));

        _session.Close([cash, card], 4500m, null, Cashier, Start.AddHours(8));

        Assert.Equal(4500m, _session.ExpectedCash);
        Assert.Equal(0m, _session.Difference);
        Assert.Equal(CashSessionStatus.Closed, _session.Status);
        Assert.Equal(Cashier, _session.ClosedBy);
    }

    [Fact]
    public void Closing_WithADifference_NeedsANote()
    {
        var cash = Pay(2500m, chosen: Cleaning0.Id);

        Assert.Throws<ArgumentException>(() => _session.Close([cash], 4400m, " ", Cashier, Start.AddHours(8)));
        Assert.True(_session.IsOpen);

        _session.Close([cash], 4400m, "Faltan 100 por vuelto mal dado", Cashier, Start.AddHours(8));
        Assert.Equal(-100m, _session.Difference);
    }

    [Fact]
    public void Closing_Twice_IsRefused()
    {
        _session.Close([], 2000m, null, Cashier, Start.AddHours(8));

        Assert.Throws<InvalidOperationException>(() => _session.Close([], 2000m, null, Cashier, Start.AddHours(9)));
    }

    [Fact]
    public void Closing_IgnoresNoPaymentOfAnotherSession()
    {
        var other = CashSession.Open(_appointment.BranchId, Cashier, 0m, Start);
        var foreign = Payment.Record(other, 1, [.. _charges], [Cleaning0.Id], 100m, PaymentMethod.Cash, null, null, Start);

        Assert.Throws<ArgumentException>(() => _session.Close([foreign], 2000m, null, Cashier, Start.AddHours(8)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0.005)]
    public void OpeningFloat_IsValidMoney(decimal openingFloat)
        => Assert.Throws<ArgumentOutOfRangeException>(() => CashSession.Open(Guid.NewGuid(), Cashier, openingFloat, Start));

    [Fact]
    public void ReceiptNumbers_AreFormatted() => Assert.Equal("RC-000042", Payment.FormatNumber(42));
}
