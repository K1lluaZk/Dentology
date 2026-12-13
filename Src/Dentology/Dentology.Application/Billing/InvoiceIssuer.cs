using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Domain.Billing;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Billing;

/// <summary>Issues an invoice inside the caller's transaction (the caller commits).</summary>
public interface IInvoiceIssuer
{
    /// <summary>
    /// Checks the receipt type, the clinic's RNC, the customer's tax id and the charges, then takes the next NCF of
    /// the type's usable range with the lowest numbers. Nothing is taken when a check fails.
    /// </summary>
    Task<Invoice> IssueAsync(
        Patient patient,
        Branch branch,
        IReadOnlyList<Charge> charges,
        InvoiceOptions options,
        Guid? cashSessionId,
        Guid? paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}

public sealed class InvoiceIssuer(
    IFiscalRepository fiscal,
    IClinicRepository clinics,
    ICurrentUserContext currentUser) : IInvoiceIssuer
{
    public async Task<Invoice> IssueAsync(
        Patient patient,
        Branch branch,
        IReadOnlyList<Charge> charges,
        InvoiceOptions options,
        Guid? cashSessionId,
        Guid? paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(patient);
        ArgumentNullException.ThrowIfNull(branch);
        ArgumentNullException.ThrowIfNull(charges);
        ArgumentNullException.ThrowIfNull(options);
        var type = ParseType(options.Type);
        var clinic = await clinics.GetByIdAsync(patient.ClinicId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(clinic?.TaxId))
        {
            throw new ConflictException(FiscalErrorCodes.ClinicTaxIdRequired, "Set the clinic's RNC before issuing invoices.");
        }

        if (charges.Any(c => c.InvoiceId is not null))
        {
            throw new BusinessRuleException(FiscalErrorCodes.ChargesAlreadyInvoiced, "Some charges are already on a valid invoice.");
        }

        var taxId = Invoice.CleanTaxId(options.CustomerTaxId);
        if (taxId is not null && !Invoice.IsValidTaxId(taxId))
        {
            throw new BusinessRuleException(FiscalErrorCodes.InvalidCustomerTaxId, "The RNC has 9 digits and the cédula 11.");
        }

        if (taxId is null && type.NeedsCustomerTaxId())
        {
            throw new BusinessRuleException(FiscalErrorCodes.CustomerTaxIdRequired, "This receipt type needs the customer's RNC or cédula.");
        }

        var today = DateOnly.FromDateTime(BranchClock.For(branch).ToLocal(utcNow));
        var sequence = (await fiscal.GetSequencesAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.Type == type && s.IsUsable(today))
            .OrderBy(s => s.From)
            .FirstOrDefault()
            ?? throw new ConflictException(FiscalErrorCodes.NoFiscalSequence, $"There is no usable NCF range for {type.Prefix()}.");

        var customerName = string.IsNullOrWhiteSpace(options.CustomerName) ? patient.FullName : options.CustomerName.Trim();
        var invoice = Invoice.Issue(sequence, charges, customerName, taxId, branch.Id, currentUser.RequireUserId(), cashSessionId, utcNow, today, paymentId);
        await fiscal.AddInvoiceAsync(invoice, cancellationToken).ConfigureAwait(false);
        return invoice;
    }

    public static FiscalReceiptType ParseType(string? type)
        => Enum.TryParse<FiscalReceiptType>(type, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(type, out _)
            ? parsed
            : throw new BusinessRuleException(FiscalErrorCodes.InvalidReceiptType, $"Use one of: {string.Join(", ", FiscalReceiptTypeNames.All)}.");
}
