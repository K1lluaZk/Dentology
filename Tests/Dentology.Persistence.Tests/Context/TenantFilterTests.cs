using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public class TenantFilterTests
{
    private static readonly Guid ClinicA = Guid.NewGuid();
    private static readonly Guid ClinicB = Guid.NewGuid();

    [Fact]
    public async Task Queries_ReturnOnlyTheCurrentClinicsRows()
    {
        using var context = await CreateWithRowsInBothClinicsAsync();

        context.CurrentUser.ClinicId = ClinicA;
        var namesA = await context.TestEntities.Select(e => e.Name).ToListAsync();
        context.CurrentUser.ClinicId = ClinicB;
        var namesB = await context.TestEntities.Select(e => e.Name).ToListAsync();

        Assert.Equal(["a"], namesA);
        Assert.Equal(["b"], namesB);
    }

    [Fact]
    public async Task Queries_WithoutTenant_ReturnNothing()
    {
        using var context = await CreateWithRowsInBothClinicsAsync();

        context.CurrentUser.ClinicId = null;

        Assert.Empty(await context.TestEntities.ToListAsync());
    }

    [Fact]
    public async Task FindById_OfAnotherClinic_ReturnsNull()
    {
        using var context = await CreateWithRowsInBothClinicsAsync();
        var rowOfB = await context.TestEntities.IgnoreQueryFilters().SingleAsync(e => e.Name == "b");
        context.ChangeTracker.Clear();

        context.CurrentUser.ClinicId = ClinicA;

        Assert.Null(await context.TestEntities.FirstOrDefaultAsync(e => e.Id == rowOfB.Id));
    }

    [Fact]
    public async Task IgnoringTheTenantFilter_KeepsTheSoftDeleteFilter()
    {
        using var context = await CreateWithRowsInBothClinicsAsync();
        var deleted = new TestEntity { Name = "deleted" };
        deleted.MarkAsDeleted(TestDbContext.Now);
        context.TestEntities.Add(deleted);
        await context.SaveChangesAsync();

        context.CurrentUser.ClinicId = null;
        var names = await context.TestEntities
            .IgnoreQueryFilters([DentologyDbContext.TenantFilter])
            .Select(e => e.Name)
            .OrderBy(n => n)
            .ToListAsync();

        Assert.Equal(["a", "b"], names);
    }

    private static async Task<TestDbContext> CreateWithRowsInBothClinicsAsync()
    {
        var context = TestDbContext.Create(ClinicA);
        context.TestEntities.Add(new TestEntity { Name = "a" });
        context.TestEntities.Add(new TestEntity { Name = "b", ClinicId = ClinicB });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return context;
    }
}
