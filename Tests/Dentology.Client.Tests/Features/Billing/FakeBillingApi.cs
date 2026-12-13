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
            null, null, null, null, null);
    }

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
        return Ok(new CashRegisterDto(BranchId, [new BranchOptionDto(BranchId, "Piantini")], Now, Session, LastClosed));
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

    private ApiError? TakeError()
    {
        var error = Error;
        Error = null;
        return error;
    }

    private static Task<ApiResult<T>> Ok<T>(T value) => Task.FromResult(ApiResult.Ok(value));

    private static Task<ApiResult<T>> Fail<T>(ApiError error) => Task.FromResult(ApiResult.Fail<T>(error));
}
