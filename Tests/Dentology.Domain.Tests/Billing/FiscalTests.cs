using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Domain.Tests.Billing;

/// <summary>Sprints 14–15 acceptance: NCF sequences (no gaps, no duplicates), invoices and voids with a reason.</summary>
public class FiscalTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly Guid Cashier = Guid.NewGuid();
    private static readonly Guid Admin = Guid.NewGuid();

    private readonly Appointment _appointment;
    private readonly List<Charge> _charges;
    private readonly CashSession _session;

    public FiscalTests()
    {
        var dentist = Guid.NewGuid();
        _appointment = new Appointment(7, Guid.NewGuid(), Guid.NewGuid(), dentist, Guid.NewGuid(), Now, Now.AddHours(1), null);
        _appointment.CheckIn(Now);
        _appointment.StartTreatment(Now.AddMinutes(5));
        var note = ClinicalNote.Start(_appointment);
        note.SaveDraft(
            new ClinicalNoteContent(null, null, "Hecho"),
            [new NoteProcedure(new Procedure("RES-01", "Resina", 3500m), Guid.Empty, 46, ToothSurfaces.None, 1), new NoteProcedure(new Procedure("PRO-01", "Limpieza", 2500m), Guid.Empty, null, ToothSurfaces.None, 1)],
            noCharge: false);
        note.Close(_appointment, dentist, Now.AddMinutes(40));
        _charges = [.. Charge.ForClosedNote(note, _appointment).OrderBy(c => c.Code, StringComparer.Ordinal)];
        _session = CashSession.Open(_appointment.BranchId, Cashier, 1000m, Now);
    }

    private static FiscalSequence Consumo(int from = 1, int to = 500) => new(FiscalReceiptType.Consumo, from, to, new DateOnly(2027, 12, 31));

    private Invoice Issue(FiscalSequence sequence, IReadOnlyList<Charge>? charges = null, string? taxId = null)
        => Invoice.Issue(sequence, charges ?? _charges, "Ana Gómez", taxId, _appointment.BranchId, Cashier, _session.Id, Now, Today);

    [Fact]
    public void Ncf_IsTheSeriesTypeAndEightDigits()
    {
        Assert.Equal("B0200000001", FiscalSequence.Format(FiscalReceiptType.Consumo, 1));
        Assert.Equal("B0199999999", FiscalSequence.Format(FiscalReceiptType.CreditoFiscal, FiscalSequence.MaxNumber));
        Assert.Equal("B14", FiscalReceiptType.RegimenEspecial.Prefix());
        Assert.Equal("B15", FiscalReceiptType.Gubernamental.Prefix());
    }

    [Fact]
    public void Numbers_AreTakenInOrder_WithoutGapsOrRepeats()
    {
        var sequence = Consumo(from: 41, to: 140);

        var taken = Enumerable.Range(0, 100).Select(_ => sequence.Take(Today)).ToList();

        Assert.Equal(Enumerable.Range(41, 100).Select(n => FiscalSequence.Format(FiscalReceiptType.Consumo, n)), taken);
        Assert.Equal(100, taken.Distinct(StringComparer.Ordinal).Count());
        Assert.True(sequence.IsExhausted);
        Assert.Equal((100, 0), (sequence.Used, sequence.Remaining));
    }

    [Fact]
    public void EveryNumberTaken_BumpsTheConcurrencyVersion()
    {
        var sequence = Consumo();
        sequence.Take(Today);
        sequence.Take(Today);

        Assert.Equal(2, sequence.Version);
    }

    [Fact]
    public void AUsedUpRange_GivesNoMoreNumbers()
    {
        var sequence = Consumo(from: 1, to: 1);
        sequence.Take(Today);

        Assert.Throws<InvalidOperationException>(() => sequence.Take(Today));
        Assert.Equal(2, sequence.Next);
    }

    [Fact]
    public void AnExpiredRange_GivesNoNumbers_AndKeepsItsNext()
    {
        var sequence = new FiscalSequence(FiscalReceiptType.Consumo, 1, 10, Today.AddDays(-1));

        Assert.False(sequence.IsUsable(Today));
        Assert.Throws<InvalidOperationException>(() => sequence.Take(Today));
        Assert.Equal(1, sequence.Next);
        Assert.True(new FiscalSequence(FiscalReceiptType.Consumo, 1, 10, Today).IsUsable(Today));
    }

    [Fact]
    public void ARetiredRange_GivesNoNumbers()
    {
        var sequence = Consumo();
        sequence.Retire();

        Assert.Throws<InvalidOperationException>(() => sequence.Take(Today));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 9)]
    [InlineData(1, 100_000_000)]
    public void AnInvalidRange_IsRefused(int from, int to)
        => Assert.ThrowsAny<ArgumentException>(() => new FiscalSequence(FiscalReceiptType.Consumo, from, to, Today));

    [Theory]
    [InlineData(FiscalReceiptType.Consumo, 500, 600, true)]
    [InlineData(FiscalReceiptType.Consumo, 501, 600, false)]
    [InlineData(FiscalReceiptType.Consumo, 1, 1, true)]
    [InlineData(FiscalReceiptType.CreditoFiscal, 1, 500, false)]
    public void Overlap_IsPerTypeAndNumber(FiscalReceiptType type, int from, int to, bool overlaps)
        => Assert.Equal(overlaps, Consumo().Overlaps(type, from, to));

    [Fact]
    public void Issuing_TakesTheNextNumber_CopiesTheLines_AndMarksTheCharges()
    {
        var sequence = Consumo(from: 7);

        var invoice = Issue(sequence);

        Assert.Equal("B0200000007", invoice.Ncf);
        Assert.Equal(8, sequence.Next);
        Assert.Equal((sequence.Id, new DateOnly(2027, 12, 31), 6000m), (invoice.FiscalSequenceId, invoice.NcfExpiresOn, invoice.Total));
        Assert.Equal(["PRO-01", "RES-01"], invoice.Lines.Select(l => l.Code));
        Assert.Equal(46, invoice.Lines[1].Tooth);
        Assert.All(_charges, c => Assert.Equal(invoice.Id, c.InvoiceId));
        Assert.Equal((_appointment.PatientId, _session.Id, InvoiceStatus.Issued), (invoice.PatientId, invoice.CashSessionId, invoice.Status));
    }

    [Fact]
    public void ARefusedInvoice_TakesNoNumber()
    {
        var sequence = new FiscalSequence(FiscalReceiptType.CreditoFiscal, 1, 10, Today);

        Assert.Throws<ArgumentException>(() => Issue(sequence, taxId: null));
        Assert.Throws<ArgumentException>(() => Issue(sequence, charges: []));
        Assert.Equal(1, sequence.Next);
        Assert.Equal("B0100000001", Issue(sequence, taxId: "131-12345-6").Ncf);
    }

    [Fact]
    public void AChargeIsOnOneInvoiceAtATime()
    {
        Issue(Consumo());

        Assert.Throws<ArgumentException>(() => Issue(Consumo()));
        Assert.Throws<ArgumentException>(() => Issue(Consumo(), [_charges[0], _charges[0]]));
    }

    [Theory]
    [InlineData("001-1234567-8", "00112345678")]
    [InlineData("131 12345 6", "131123456")]
    public void CustomerTaxId_IsKeptAsDigits(string typed, string kept)
        => Assert.Equal(kept, Issue(new FiscalSequence(FiscalReceiptType.CreditoFiscal, 1, 10, Today), taxId: typed).CustomerTaxId);

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567890")]
    [InlineData("13112345A")]
    public void AWrongTaxId_IsRefused_EvenOnConsumo(string taxId)
        => Assert.Throws<ArgumentException>(() => Issue(Consumo(), taxId: taxId));

    [Fact]
    public void Consumo_NeedsNoTaxId_TheOthersDo()
    {
        Assert.False(FiscalReceiptType.Consumo.NeedsCustomerTaxId());
        Assert.True(FiscalReceiptType.CreditoFiscal.NeedsCustomerTaxId());
        Assert.True(FiscalReceiptType.Gubernamental.NeedsCustomerTaxId());
        Assert.Null(Issue(Consumo()).CustomerTaxId);
    }

    [Fact]
    public void VoidingAnInvoice_KeepsItsNcf_AndFreesTheCharges()
    {
        var sequence = Consumo();
        var invoice = Issue(sequence);

        invoice.Void("  Datos del cliente erróneos ", _charges, Admin, Now.AddMinutes(5));

        Assert.Equal((InvoiceStatus.Voided, "Datos del cliente erróneos", Admin), (invoice.Status, invoice.VoidReason, invoice.VoidedBy));
        Assert.Equal("B0200000001", invoice.Ncf);
        Assert.All(_charges, c => Assert.Null(c.InvoiceId));
        Assert.Equal("B0200000002", Issue(sequence).Ncf);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void AVoid_NeedsAReason(string? reason)
    {
        var invoice = Issue(Consumo());

        Assert.Throws<ArgumentException>(() => invoice.Void(reason!, _charges, Admin, Now));
        Assert.False(invoice.IsVoided);
        Assert.Throws<ArgumentException>(() => invoice.Void(new string('x', Invoice.VoidReasonMaxLength + 1), _charges, Admin, Now));
    }

    [Fact]
    public void AnInvoice_IsVoidedOnce()
    {
        var invoice = Issue(Consumo());
        invoice.Void("Error", _charges, Admin, Now);

        Assert.Throws<InvalidOperationException>(() => invoice.Void("Otra vez", _charges, Admin, Now));
    }

    [Fact]
    public void VoidingAPayment_GivesTheBalanceBack_AndLeavesItOutOfTheExpectedCash()
    {
        var payment = Payment.Record(_session, 1, _charges, [.. _charges.Select(c => c.Id)], 4000m, PaymentMethod.Cash, null, null, Now);
        var unpaid = _charges.Where(c => !c.IsPaid).ToList();
        var card = Payment.Record(_session, 2, unpaid, [.. unpaid.Select(c => c.Id)], 500m, PaymentMethod.Card, "1234", null, Now);
        Assert.Equal(5000m, _session.ExpectedCashFrom([payment, card]));

        payment.Void("Monto equivocado", _session, _charges, Admin, Now.AddMinutes(1));

        Assert.True(payment.IsVoided);
        Assert.Equal(("Monto equivocado", Admin), (payment.VoidReason, payment.VoidedBy));
        Assert.Equal(5500m, _charges.Sum(c => c.Balance));
        Assert.Equal(1000m, _session.ExpectedCashFrom([payment, card]));
    }

    [Fact]
    public void APayment_IsVoidedOnlyWhileItsShiftIsOpen()
    {
        var payment = Payment.Record(_session, 1, _charges, [.. _charges.Select(c => c.Id)], 1000m, PaymentMethod.Cash, null, null, Now);
        var other = CashSession.Open(_appointment.BranchId, Admin, 0m, Now);

        Assert.Throws<InvalidOperationException>(() => payment.Void("Error", other, _charges, Admin, Now));
        _session.Close([payment], 2000m, null, Cashier, Now.AddHours(1));
        Assert.Throws<InvalidOperationException>(() => payment.Void("Error", _session, _charges, Admin, Now.AddHours(2)));
        Assert.False(payment.IsVoided);
    }

    [Fact]
    public void APaymentVoid_NeedsAReason_AndHappensOnce()
    {
        var payment = Payment.Record(_session, 1, _charges, [.. _charges.Select(c => c.Id)], 1000m, PaymentMethod.Cash, null, null, Now);

        Assert.Throws<ArgumentException>(() => payment.Void(" ", _session, _charges, Admin, Now));
        Assert.Equal(1000m, _charges.Sum(c => c.PaidAmount));
        payment.Void("Error", _session, _charges, Admin, Now);
        Assert.Throws<InvalidOperationException>(() => payment.Void("Error", _session, _charges, Admin, Now));
        Assert.Equal(0m, _charges.Sum(c => c.PaidAmount));
    }
}
