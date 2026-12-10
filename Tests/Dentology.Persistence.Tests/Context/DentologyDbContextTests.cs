using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public class DentologyDbContextTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SoftDeletedEntities_AreHiddenFromQueries()
    {
        using var context = TestDbContext.Create();
        var kept = new TestEntity { Name = "kept" };
        var deleted = new TestEntity { Name = "deleted" };
        deleted.MarkAsDeleted(Now);
        context.TestEntities.AddRange(kept, deleted);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var names = await context.TestEntities.Select(e => e.Name).ToListAsync();

        Assert.Equal(["kept"], names);
    }

    [Fact]
    public async Task SoftDeletedEntities_AreVisibleWhenFilterIsIgnored()
    {
        using var context = TestDbContext.Create();
        var deleted = new TestEntity { Name = "deleted" };
        deleted.MarkAsDeleted(Now);
        context.TestEntities.Add(deleted);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var all = await context.TestEntities
            .IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .ToListAsync();

        var entity = Assert.Single(all);
        Assert.True(entity.IsDeleted);
    }

    [Fact]
    public async Task DateTimes_AreReadBackAsUtc()
    {
        using var context = TestDbContext.Create();
        var entity = new TestEntity { Name = "dated", CreatedAt = Now, UpdatedAt = Now };
        entity.MarkAsDeleted(Now);
        context.TestEntities.Add(entity);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var loaded = await context.TestEntities.IgnoreQueryFilters().SingleAsync();

        Assert.Equal(DateTimeKind.Utc, loaded.CreatedAt.Kind);
        Assert.Equal(Now, loaded.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, loaded.UpdatedAt!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, loaded.DeletedAt!.Value.Kind);
    }

    [Fact]
    public async Task NullDateTimes_StayNull()
    {
        using var context = TestDbContext.Create();
        context.TestEntities.Add(new TestEntity { Name = "fresh", CreatedAt = Now });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var loaded = await context.TestEntities.SingleAsync();

        Assert.Null(loaded.UpdatedAt);
        Assert.Null(loaded.DeletedAt);
    }
}
