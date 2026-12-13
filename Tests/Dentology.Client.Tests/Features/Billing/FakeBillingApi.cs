using System.Net;
using System.Text.Json;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Tests.Features.Billing;

/// <summary>A branch's cash register and one patient's account held in memory; records every call.</summary>
internal sealed class FakeBillingApi : IBillingApi
{
    public static readonly Guid BranchId = Guid.NewGuid();
    public static readonly Guid PatientId = Guid.NewGuid();
    public static readonly Guid VisitA = Guid.NewGuid();
    public static readonly Guid VisitB = Guid.NewGuid();
    public static readonly DateTime Now = new(2026, 12, 10, 11, 30, 0);

    public static readonly ChargeDto Resin = Charge(VisitA, "RES-01", "Restauración con resina", 36, 3500m, 0m);
    public static readonly ChargeDto Cleaning = Charge(VisitB, "PRO-01", "Limpieza y profilaxis", null, 2500m, 1000m);

    public CashSessionDto? Session { get; set; } = OpenSession(2000m, cash: 4000m, card: 0m, transfer: 1500m);

    public CashSessionDto? LastClosed { get; set; }

    public PatientAccountDto Account { get; set; } = new(PatientId, "Camila Vargas", "HC-0001", 5000m, [Resin, Cleaning], []);

    public List<PendingAccountDto> Pending { get; } = [new(PatientId, "Camila Vargas", "HC-0001", "809-555-0101", 5000m, 2, Now.AddDays(-3))];

    public List<PaymentDto> Payments { get; } = [];

    public List<RecordPaymentRequest> Recorded { get; } = [];

    public List<OpenCashSessionRequest> Opened { get; } = [];

    public List<(Guid Id, CloseCashSessionRequest Request)> Closed { get; } = [];

    public List<Guid> ReceiptRequests { get; } = [];

    public List<Guid?> RegisterRequests { get; } = [];

    /// <summary>Other cashiers' open shifts at the branch.</summary>
    public List<CashSessionDto> OtherOpen { get; } = [];

    /// <summary>Shifts by id, for the closing page's <c>?turno=</c>.</summary>
    public Dictionary<Guid, CashSessionDto> Sessions { get; } = [];

    public List<InvoiceDto> SessionInvoices { get; } = [];

    public List<ReceiptTypeOptionDto> ReceiptTypes { get; } =
    [
        new(FiscalReceiptTypeNames.Consumo, "B02", true, false),
        new(FiscalReceiptTypeNames.CreditoFiscal, "B01", true, true),
        new(FiscalReceiptTypeNames.RegimenEspecial, "B14", false, true),
        new(FiscalReceiptTypeNames.Gubernamental, "B15", false, true),
    ];

    public List<(Guid Id, string Reason)> PaymentVoids { get; } = [];

    public List<(Guid Id, string Reason)> InvoiceVoids { get; } = [];

    public List<IssueInvoiceRequest> Issued { get; } = [];

    public List<Guid> InvoicePdfRequests { get; } = [];

    public List<Guid> ReportRequests { get; } = [];

    /// <summary>Answer for the next record, open or close, when set.</summary>
    public ApiError? Error { get; set; }

    public static ApiError Problem(HttpStatusCode status, string code) => new(status, code, new Dictionary<string, JsonElement>());

    public static ChargeDto Charge(Guid appointmentId, string code, string name, int? tooth, decimal amount, decimal paid)
        => new(Guid.NewGuid(), appointmentId, "CT-0001", code, name, tooth, null, 1, amount, paid, amount - paid, Now.AddDays(-1));

    public static CashSessionDto OpenSession(decimal openingFloat, decimal cash, decimal card, decimal transfer)
    {
        MethodTotalDto[] byMethod =
        [
            new(PaymentMethods.Cash, cash > 0 ? 2 : 0, cash),
            new(PaymentMethods.Card, card > 0 ? 1 : 0, card),
            new(PaymentMethods.Transfer, transfer > 0 ? 1 : 0, transfer),
        ];
        return new(
            Guid.NewGuid(), BranchId, "Piantini", "Open", Now.Date.AddHours(7.75), "Laura Peña", openingFloat,
            byMethod.Sum(m => m.Count), byMethod.Sum(m => m.Amount), byMethod, cash, openingFloat + cash,
            null, null, null, null, null)
        {
            CanClose = true,
        };
    }

    public static InvoiceDto Invoice(string ncf, decimal total, string status = "Issued", string type = FiscalReceiptTypeNames.Consumo) => new(
        Guid.NewGuid(), ncf, type, PatientId, "Camila Vargas", "HC-0001", "Camila Vargas", null, Now, "Laura Peña", new DateOnly(2027, 12, 31),
        null, null, [], total, status, status == "Voided" ? Now : null, status == "Voided" ? "Ana Admin" : null, status == "Voided" ? "Error" : null);

    public static PaymentDto Payment(string number, decimal amount, string method, string? reference = null) => new(
        Guid.NewGuid(), number, PatientId, "Camila Vargas", "HC-0001", amount, method, reference, null, Now, "Laura Peña",
        Guid.Empty, 0m, []);

    public Task<ApiResult<List<PendingAccountDto>>> GetPendingAsync(CancellationToken cancellationToken = default)
        => Ok(Pending.ToList());

    public Task<ApiResult<PatientAccountDto>> GetAccountAsync(Guid patientId, CancellationToken cancellationToken = default)
        => patientId == Account.PatientId ? Ok(Account) : Fail<PatientAccountDto>(Problem(HttpStatusCode.NotFound, "not_found"));

    public Task<ApiResult<PaymentDto>> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default)
    {
        Recorded.Add(request);
        if (TakeError() is { } error)
        {
            return Fail<PaymentDto>(error);
        }

        var left = request.Amount;
        List<ChargeDto> charges = [.. Account.Charges.Select(c =>
        {
            if (!request.ChargeIds.Contains(c.Id) || left <= 0)
            {
                return c;
            }

            var paid = Math.Min(left, c.Balance);
            left -= paid;
            return c with { PaidAmount = c.PaidAmount + paid, Balance = c.Balance - paid };
        })];
        Account = Account with { Charges = charges, Balance = charges.Sum(c => c.Balance) };
        var payment = Payment($"RC-{Payments.Count + 1:000000}", request.Amount, request.Method, request.Reference) with { BalanceAfter = Account.Balance };
        if (request.Invoice is not null)
        {
            var invoice = Invoice($"B02{Account.Invoices.Count + 1:00000000}", request.ChargeIds.Sum(id => Account.Charges.Single(c => c.Id == id).Amount));
            Account = Account with
            {
                Charges = [.. Account.Charges.Select(c => request.ChargeIds.Contains(c.Id) ? c with { InvoiceId = invoice.Id, InvoiceNcf = invoice.Ncf } : c)],
                Invoices = [invoice, .. Account.Invoices],
            };
            payment = payment with { InvoiceId = invoice.Id, InvoiceNcf = invoice.Ncf };
        }

        Payments.Add(payment);
        return Ok(payment);
    }

    public Task<ApiResult<byte[]>> GetReceiptAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        ReceiptRequests.Add(paymentId);
        return Ok("%PDF-1.4"u8.ToArray());
    }

    public Task<ApiResult<CashRegisterDto>> GetCashRegisterAsync(Guid? branchId = null, CancellationToken cancellationToken = default)
    {
        RegisterRequests.Add(branchId);
        return Ok(new CashRegisterDto(BranchId, [new BranchOptionDto(BranchId, "Piantini")], Now, Session, LastClosed) { OtherOpen = [.. OtherOpen] });
    }

    public Task<ApiResult<CashSessionDto>> OpenSessionAsync(OpenCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        Opened.Add(request);
        if (TakeError() is { } error)
        {
            return Fail<CashSessionDto>(error);
        }

        Session = OpenSession(request.OpeningFloat, 0m, 0m, 0m);
        return Ok(Session);
    }

    public Task<ApiResult<CashSessionDto>> CloseSessionAsync(Guid sessionId, CloseCashSessionRequest request, CancellationToken cancellationToken = default)
    {
        Closed.Add((sessionId, request));
        if (TakeError() is { } error)
        {
            return Fail<CashSessionDto>(error);
        }

        var closed = Session! with
        {
            Status = "Closed",
            ClosedAt = Now,
            ClosedBy = "Laura Peña",
            CountedCash = request.CountedCash,
            Difference = request.CountedCash - Session.ExpectedCash,
            Notes = request.Notes,
        };
        Session = null;
        LastClosed = closed;
        return Ok(closed);
    }

    public Task<ApiResult<List<PaymentDto>>> GetSessionPaymentsAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => Ok(Payments.ToList());

    public Task<ApiResult<CashSessionDto>> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => Sessions.TryGetValue(sessionId, out var session) ? Ok(session)
            : Session?.Id == sessionId ? Ok(Session)
            : Fail<CashSessionDto>(Problem(HttpStatusCode.NotFound, "not_found"));

    public Task<ApiResult<List<InvoiceDto>>> GetSessionInvoicesAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => Ok(SessionInvoices.ToList());

    public Task<ApiResult<byte[]>> GetSessionReportAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        ReportRequests.Add(sessionId);
        return Ok("%PDF-1.4"u8.ToArray());
    }

    public Task<ApiResult<PaymentDto>> VoidPaymentAsync(Guid paymentId, VoidRequest request, CancellationToken cancellationToken = default)
    {
        PaymentVoids.Add((paymentId, request.Reason));
        if (TakeError() is { } error)
        {
            return Fail<PaymentDto>(error);
        }

        var index = Payments.FindIndex(p => p.Id == paymentId);
        Payments[index] = Payments[index] with { Status = "Voided", VoidReason = request.Reason, VoidedBy = "Ana Admin" };
        return Ok(Payments[index]);
    }

    public Task<ApiResult<List<ReceiptTypeOptionDto>>> GetReceiptTypesAsync(CancellationToken cancellationToken = default)
        => Ok(ReceiptTypes.ToList());

    public Task<ApiResult<InvoiceDto>> IssueInvoiceAsync(IssueInvoiceRequest request, CancellationToken cancellationToken = default)
    {
        Issued.Add(request);
        if (TakeError() is { } error)
        {
            return Fail<InvoiceDto>(error);
        }

        var invoice = Invoice($"B02{Account.Invoices.Count + 1:00000000}", request.ChargeIds.Sum(id => Account.Charges.Single(c => c.Id == id).Amount));
        Account = Account with
        {
            Charges = [.. Account.Charges.Select(c => request.ChargeIds.Contains(c.Id) ? c with { InvoiceId = invoice.Id, InvoiceNcf = invoice.Ncf } : c)],
            Invoices = [invoice, .. Account.Invoices],
        };
        return Ok(invoice);
    }

    public Task<ApiResult<byte[]>> GetInvoicePdfAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        InvoicePdfRequests.Add(invoiceId);
        return Ok("%PDF-1.4"u8.ToArray());
    }

    public Task<ApiResult<InvoiceDto>> VoidInvoiceAsync(Guid invoiceId, VoidRequest request, CancellationToken cancellationToken = default)
    {
        InvoiceVoids.Add((invoiceId, request.Reason));
        if (TakeError() is { } error)
        {
            return Fail<InvoiceDto>(error);
        }

        var voided = Account.Invoices.Single(i => i.Id == invoiceId) with { Status = "Voided", VoidReason = request.Reason, VoidedBy = "Ana Admin" };
        Account = Account with
        {
            Invoices = [.. Account.Invoices.Select(i => i.Id == invoiceId ? voided : i)],
            Charges = [.. Account.Charges.Select(c => c.InvoiceId == invoiceId ? c with { InvoiceId = null, InvoiceNcf = null } : c)],
        };
        return Ok(voided);
    }

    private ApiError? TakeError()
    {
        var error = Error;
        Error = null;
        return error;
    }

    private static Task<ApiResult<T>> Ok<T>(T value) => Task.FromResult(ApiResult.Ok(value));

    private static Task<ApiResult<T>> Fail<T>(ApiError error) => Task.FromResult(ApiResult.Fail<T>(error));
}
