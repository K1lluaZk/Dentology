using Dentology.Domain.Core;

namespace Dentology.Domain.Tests.Core;

public class BaseEntityTests
{
    private sealed class TestEntity : BaseEntity;

    [Fact]
    public void NewEntity_HasIdAndIsNotDeleted()
    {
        var entity = new TestEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
        Assert.False(entity.IsDeleted);
        Assert.Null(entity.DeletedAt);
    }

    [Fact]
    public void MarkAsDeleted_SetsFlagAndTimestamp()
    {
        var entity = new TestEntity();
        var now = new DateTime(2026, 12, 9, 14, 0, 0, DateTimeKind.Utc);

        entity.MarkAsDeleted(now);

        Assert.True(entity.IsDeleted);
        Assert.Equal(now, entity.DeletedAt);
    }

    [Fact]
    public void MarkAsDeleted_Twice_KeepsOriginalTimestamp()
    {
        var entity = new TestEntity();
        var first = new DateTime(2026, 12, 9, 14, 0, 0, DateTimeKind.Utc);

        entity.MarkAsDeleted(first);
        entity.MarkAsDeleted(first.AddHours(1));

        Assert.Equal(first, entity.DeletedAt);
    }

    [Fact]
    public void MarkAsDeleted_WithNonUtcTime_Throws()
    {
        var entity = new TestEntity();
        var local = new DateTime(2026, 12, 9, 14, 0, 0, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => entity.MarkAsDeleted(local));
        Assert.False(entity.IsDeleted);
    }
}
