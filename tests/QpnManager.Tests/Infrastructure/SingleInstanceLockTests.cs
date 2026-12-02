using QpnManager.Infrastructure.Safety;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class SingleInstanceLockTests
{
    [Fact]
    public void Second_instance_cannot_acquire_the_same_lock()
    {
        var name = "QpnManager.Test.Lock." + Guid.NewGuid().ToString("N");

        using var first = SingleInstanceLock.TryAcquire(name);
        Assert.True(first.IsAcquired);

        using var second = SingleInstanceLock.TryAcquire(name);
        Assert.False(second.IsAcquired);
    }

    [Fact]
    public void Lock_can_be_reacquired_after_dispose()
    {
        var name = "QpnManager.Test.Lock." + Guid.NewGuid().ToString("N");

        using (var first = SingleInstanceLock.TryAcquire(name))
        {
            Assert.True(first.IsAcquired);
        }

        using var second = SingleInstanceLock.TryAcquire(name);
        Assert.True(second.IsAcquired);
    }
}