using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Domain.Billing;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Pdf;

namespace Dentology.Application.Billing;

public interface IFiscalService
{
    /// <summary>Every NCF range of the clinic (Admin).</summary>
    Task<IReadOnlyList<FiscalSequenceDto>> GetSequencesAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds a DGII-authorized range. 400 <c>fiscal_range_overlap</c> when it shares numbers with one of its type.</summary>
    Task<FiscalSequenceDto> AddSequenceAsync(AddFiscalSequenceRequest request, CancellationToken cancellationToken = default);

    /// <summary>Retires a range: no more numbers are taken from it.</summary>
    Task<FiscalSequenceDto> RetireSequenceAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The receipt types and whether a usable range exists for each today.</summary>
    Task<IReadOnlyList<ReceiptTypeOptionDto>> GetReceiptTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>Issues an invoice for uninvoiced charges of one patient, without a payment.</summary>
    Task<InvoiceDto> IssueAsync(IssueInvoiceRequest request, CancellationToken cancellationToken = default);

    Task<InvoiceDto> GetInvoiceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<(byte[] Pdf, string FileName)> GetInvoicePdfAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Voids the invoice (Admin, with a reason). Its NCF stays used; its charges may be invoiced again.</summary>
    Task<InvoiceDto> VoidInvoiceAsync(Guid id, VoidRequest request, CancellationToken cancellationToken = default);
}

/// <summary>NCF ranges and fiscal invoices (work plan Sprints 14–15).</summary>
public sealed class FiscalService(
    IFiscalRepository fiscal,
    IBillingRepository billing,
    IPatientRepository patients,
    IRepository<Branch> branches,
    IClinicRepository clinics,
    IUserRepository users,
    ISchedulingLookup lookup,
    IInvoiceIssuer issuer,
    IUnitOfWork unitOfWork,
    ICurrentUserContext currentUser,
    IInvoiceRenderer renderer,
    TimeProvider timeProvider) : IFiscalService
{
    /// <summary>Days before expiry when a range is flagged.</summary>
    private const int ExpiryWarningDays = 30;

    public async Task<IReadOnlyList<FiscalSequenceDto>> GetSequencesAsync(CancellationToken cancellationToken = default)
    {
        var today = await TodayAsync(cancellationToken).ConfigureAwait(false);
        return [.. (await fiscal.GetSequencesAsync(cancellationToken).ConfigureAwait(false)).Select(s => ToDto(s, today))];
    }

    public async Task<FiscalSequenceDto> AddSequenceAsync(AddFiscalSequenceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = InvoiceIssuer.ParseType(request.Type);
        var today = await TodayAsync(cancellationToken).ConfigureAwait(false);
        if (request.From < 1 || request.To < request.From || request.To > FiscalSequence.MaxNumber || request.ExpiresOn < today)
        {
            throw new BusinessRuleException(FiscalErrorCodes.InvalidFiscalRange, "The range runs from 1 to 99,999,999, first to last, and has not expired.");
        }

        var existing = await fiscal.GetSequencesAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Any(s => s.Overlaps(type, request.From, request.To)))
        {
            throw new BusinessRuleException(FiscalErrorCodes.FiscalRangeOverlap, "The range shares numbers with another range of the same type.");
        }

        var sequence = new FiscalSequence(type, request.From, request.To, request.ExpiresOn);
        await fiscal.AddSequenceAsync(sequence, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(sequence, today);
    }

    public async Task<FiscalSequenceDto> RetireSequenceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var sequence = await fiscal.GetSequenceAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(FiscalSequence), id);
        if (sequence.IsActive)
        {
            sequence.Retire();
            await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        }

        return ToDto(sequence, await TodayAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<ReceiptTypeOptionDto>> GetReceiptTypesAsync(CancellationToken cancellationToken = default)
    {
        var today = await TodayAsync(cancellationToken).ConfigureAwait(false);
        var sequences = await fiscal.GetSequencesAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. FiscalReceiptTypeNames.All.Select(name =>
            {
                var type = Enum.Parse<FiscalReceiptType>(name);
                return new ReceiptTypeOptionDto(name, type.Prefix(), sequences.Any(s => s.Type == type && s.IsUsable(today)), type.NeedsCustomerTaxId());
            }),
        ];
    }

    public async Task<InvoiceDto> IssueAsync(IssueInvoiceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await PatientAsync(request.PatientId, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        var chosen = request.ChargeIds.Distinct().ToList();
        var charges = (await billing.GetChargesAsync(patient.Id, cancellationToken).ConfigureAwait(false)).Where(c => chosen.Contains(c.Id)).ToList();
        if (chosen.Count == 0 || charges.Count != chosen.Count)
        {
            throw new BusinessRuleException(BillingErrorCodes.InvalidCharges, "Pick one or more of the patient's charges.");
        }

        var me = currentUser.RequireUserId();
        var session = await billing.GetOpenSessionAsync(branch.Id, me, cancellationToken).ConfigureAwait(false);
        var invoice = await issuer.IssueAsync(patient, branch, charges, request.Invoice, session?.Id, null, timeProvider.GetUtcNow().UtcDateTime, cancellationToken)
            .ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(invoice, patient, cancellationToken).ConfigureAwait(false);
    }

    public async Task<InvoiceDto> GetInvoiceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var invoice = await InvoiceAsync(id, cancellationToken).ConfigureAwait(false);
        var patient = await PatientAsync(invoice.PatientId, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(invoice, patient, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(byte[] Pdf, string FileName)> GetInvoicePdfAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var invoice = await InvoiceAsync(id, cancellationToken).ConfigureAwait(false);
        var patient = await PatientAsync(invoice.PatientId, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(invoice.BranchId, cancellationToken).ConfigureAwait(false);
        var clinic = await clinics.GetByIdAsync(invoice.ClinicId, cancellationToken).ConfigureAwait(false);
        var dto = await ToDtoAsync(invoice, patient, cancellationToken).ConfigureAwait(false);
        var pdf = renderer.Render(new InvoiceModel(
            clinic?.Name ?? string.Empty,
            clinic?.TaxId,
            branch.Name,
            branch.Address,
            branch.Phone,
            dto.Ncf,
            dto.Type,
            dto.NcfExpiresOn,
            dto.IssuedAt,
            dto.CustomerName,
            dto.CustomerTaxId,
            dto.PatientName,
            dto.PatientRecordNumber,
            [.. dto.Lines.Select(l => new InvoiceModelLine(l.Code, l.Name, l.Tooth, l.Surfaces, l.Quantity, l.UnitPrice, l.Amount))],
            dto.Total,
            dto.IssuedBy,
            dto.VoidedAt,
            dto.VoidReason));
        return (pdf, $"factura-{dto.Ncf}.pdf");
    }

    public async Task<InvoiceDto> VoidInvoiceAsync(Guid id, VoidRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invoice = await InvoiceAsync(id, cancellationToken).ConfigureAwait(false);
        if (invoice.IsVoided)
        {
            throw new ConflictException(FiscalErrorCodes.AlreadyVoided, "The invoice is already voided.");
        }

        var reason = VoidReason(request, Invoice.VoidReasonMaxLength);
        var charges = await billing.GetChargesAsync(invoice.Lines.Select(l => l.ChargeId), cancellationToken).ConfigureAwait(false);
        invoice.Void(reason, charges, currentUser.RequireUserId(), timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var patient = await PatientAsync(invoice.PatientId, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(invoice, patient, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The trimmed reason; 400 <c>void_reason_required</c> when blank or too long.</summary>
    internal static string VoidReason(VoidRequest request, int maxLength)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        return reason.Length is > 0 && reason.Length <= maxLength
            ? reason
            : throw new BusinessRuleException(FiscalErrorCodes.VoidReasonRequired, $"A void needs a reason of at most {maxLength} characters.");
    }

    private static FiscalSequenceDto ToDto(FiscalSequence sequence, DateOnly today)
    {
        var size = sequence.To - sequence.From + 1;
        return new FiscalSequenceDto(
            sequence.Id,
            sequence.Type.ToString(),
            sequence.Type.Prefix(),
            sequence.From,
            sequence.To,
            sequence.Next,
            sequence.Used,
            sequence.Remaining,
            sequence.ExpiresOn,
            sequence.IsActive,
            sequence.IsUsable(today),
            sequence.IsActive && sequence.Remaining <= Math.Max(20, size / 10),
            sequence.IsActive && !sequence.IsExpired(today) && sequence.ExpiresOn.DayNumber - today.DayNumber <= ExpiryWarningDays,
            sequence.IsUsable(today) ? FiscalSequence.Format(sequence.Type, sequence.Next) : null);
    }

    private async Task<InvoiceDto> ToDtoAsync(Invoice invoice, Patient patient, CancellationToken cancellationToken)
    {
        var branch = await lookup.BranchAsync(invoice.BranchId, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(invoice.UserIds().Distinct(), cancellationToken).ConfigureAwait(false);
        return invoice.ToDto(patient, BranchClock.For(branch), names);
    }

    /// <summary>Today at the user's branch (else the clinic's first branch): ranges expire by the local date.</summary>
    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken)
    {
        var me = await users.GetByIdAsync(currentUser.RequireUserId(), cancellationToken).ConfigureAwait(false);
        var all = await branches.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var branch = all.FirstOrDefault(b => b.Id == me?.BranchId) ?? all.OrderBy(b => b.Name, StringComparer.CurrentCulture).FirstOrDefault() ?? new Branch("default");
        return BranchClock.For(branch).Today(timeProvider);
    }

    private async Task<Invoice> InvoiceAsync(Guid id, CancellationToken cancellationToken)
        => await fiscal.GetInvoiceAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(Invoice), id);

    private async Task<Patient> PatientAsync(Guid id, CancellationToken cancellationToken)
        => await patients.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException(nameof(Patient), id);
}
