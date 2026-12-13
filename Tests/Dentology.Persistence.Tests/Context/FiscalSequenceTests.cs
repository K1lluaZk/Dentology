using Dentology.Domain.Billing;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public class FiscalSequenceTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public async Task TakingNumbers_IsSaved_InOrder()
    {
        using var context = TestDbContext.Create();
        var sequence = new FiscalSequence(FiscalReceiptType.Consumo, 1, 10, Today.AddYears(1));
        context.Add(sequence);
        await context.SaveChangesAsync();

        sequence.Take(Today);
        sequence.Take(Today);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var saved = await context.FiscalSequences.SingleAsync();
        Assert.Equal((3, 2, FiscalReceiptType.Consumo), (saved.Next, saved.Version, saved.Type));
    }

    [Fact]
    public async Task TwoCashiersTakingTheSameNumber_TheSecondIsRejected()
    {
        using var context = TestDbContext.Create();
        var sequence = new FiscalSequence(FiscalReceiptType.Consumo, 1, 10, Today.AddYears(1));
        context.Add(sequence);
        await context.SaveChangesAsync();

        // Another cashier took B0200000001 and saved first.
        await context.Database.ExecuteSqlRawAsync("UPDATE FiscalSequences SET Next = 2, Version = 1");
        Assert.Equal("B0200000001", sequence.Take(Today));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => context.SaveChangesAsync());
    }
}
