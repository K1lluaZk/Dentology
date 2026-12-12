namespace Dentology.Domain.Billing;

/// <summary>The part of a payment that went to one charge (owned by <see cref="Payment"/>).</summary>
public sealed class PaymentAllocation
{
    private PaymentAllocation()
    {
    }

    internal PaymentAllocation(Guid chargeId, decimal amount)
    {
        ChargeId = chargeId;
        Amount = amount;
    }

    public Guid ChargeId { get; private set; }

    public decimal Amount { get; private set; }
}
