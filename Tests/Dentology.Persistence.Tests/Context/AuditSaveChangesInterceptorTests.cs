using System.Text.Json;
using Dentology.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public class AuditSaveChangesInterceptorTests
{
    [Fact]
    public async Task NewEntity_GetsTheCurrentClinicAndCreationFields()
    {
        using var context = TestDbContext.Create();
        var entity = new TestEntity { Name = "new" };

        context.TestEntities.Add(entity);
        await context.SaveChangesAsync();

        Assert.Equal(context.CurrentUser.ClinicId, entity.ClinicId);
        Assert.Equal(TestDbContext.Now, entity.CreatedAt);
        Assert.Equal(context.CurrentUser.UserId.ToString(), entity.CreatedBy);
        Assert.Null(entity.UpdatedAt);
    }

    [Fact]
    public async Task NewEntity_WithoutTenant_IsRejected()
    {
        using var context = TestDbContext.Create();
        context.CurrentUser.ClinicId = null;

        context.TestEntities.Add(new TestEntity { Name = "orphan" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task ModifiedEntity_GetsUpdateFields_AndKeepsItsClinic()
    {
        using var context = TestDbContext.Create();
        var entity = new TestEntity { Name = "before" };
        context.TestEntities.Add(entity);
        await context.SaveChangesAsync();
        var clinicId = entity.ClinicId;

        entity.Name = "after";
        entity.ClinicId = Guid.NewGuid();
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var loaded = await context.TestEntities.SingleAsync();
        Assert.Equal("after", loaded.Name);
        Assert.Equal(clinicId, loaded.ClinicId);
        Assert.Equal(TestDbContext.Now, loaded.UpdatedAt);
        Assert.Equal(context.CurrentUser.UserId.ToString(), loaded.UpdatedBy);
    }

    [Fact]
    public async Task Remove_IsASoftDelete()
    {
        using var context = TestDbContext.Create();
        var entity = new TestEntity { Name = "to delete" };
        context.TestEntities.Add(entity);
        await context.SaveChangesAsync();

        context.TestEntities.Remove(entity);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Assert.Empty(await context.TestEntities.ToListAsync());
        var row = await context.TestEntities.IgnoreQueryFilters().SingleAsync();
        Assert.True(row.IsDeleted);
        Assert.Equal(TestDbContext.Now, row.DeletedAt);
    }

    [Fact]
    public async Task AuditedEntity_WritesCreateUpdateAndDeleteEntries()
    {
        using var context = TestDbContext.Create();
        var entity = new AuditedTestEntity { Name = "first", Secret = "s1" };
        context.AuditedEntities.Add(entity);
        await context.SaveChangesAsync();

        entity.Name = "second";
        await context.SaveChangesAsync();

        context.AuditedEntities.Remove(entity);
        await context.SaveChangesAsync();

        var logs = await context.AuditLogs.OrderBy(l => l.CreatedAt).ThenBy(l => l.Action).ToListAsync();
        Assert.Equal([AuditAction.Created, AuditAction.Updated, AuditAction.Deleted], logs.Select(l => l.Action).Order());
        Assert.All(logs, log =>
        {
            Assert.Equal(entity.Id, log.EntityId);
            Assert.Equal(nameof(AuditedTestEntity), log.EntityName);
            Assert.Equal(entity.ClinicId, log.ClinicId);
            Assert.Equal(context.CurrentUser.UserId, log.UserId);
        });

        var update = logs.Single(l => l.Action == AuditAction.Updated);
        using var changes = JsonDocument.Parse(update.Changes);
        Assert.Equal("first", changes.RootElement.GetProperty("Name").GetProperty("Old").GetString());
        Assert.Equal("second", changes.RootElement.GetProperty("Name").GetProperty("New").GetString());
    }

    [Fact]
    public async Task AuditLog_NeverContainsIgnoredProperties()
    {
        using var context = TestDbContext.Create();
        var entity = new AuditedTestEntity { Name = "name", Secret = "hidden" };
        context.AuditedEntities.Add(entity);
        await context.SaveChangesAsync();

        var created = await context.AuditLogs.SingleAsync();

        Assert.DoesNotContain("Secret", created.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", created.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeOfOnlyIgnoredProperties_WritesNoEntry()
    {
        using var context = TestDbContext.Create();
        var entity = new AuditedTestEntity { Name = "name", Secret = "old" };
        context.AuditedEntities.Add(entity);
        await context.SaveChangesAsync();

        entity.Secret = "new";
        await context.SaveChangesAsync();

        Assert.Equal(1, await context.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task NotAuditedEntity_WritesNoEntry()
    {
        using var context = TestDbContext.Create();

        context.TestEntities.Add(new TestEntity { Name = "plain" });
        await context.SaveChangesAsync();

        Assert.Empty(await context.AuditLogs.ToListAsync());
    }
}
