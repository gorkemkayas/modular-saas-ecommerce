using BuildingBlocks.Application.Abstractions.Locking;
using RedLockNet;

namespace BuildingBlocks.Infrastructure.Locking;

internal sealed class RedLockNetDistributedLockHandle : IDistributedLockHandle
{
    private readonly IRedLock _lease;
    private readonly PeriodicTimer _timer;
    private readonly Task _lifetime;
    private volatile bool _lost;

    internal RedLockNetDistributedLockHandle(IRedLock lease, TimeSpan duration)
    {
        _lease = lease;
        _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Min(250, duration.TotalMilliseconds / 4)));
        _lifetime = MonitorAsync();
    }

    public bool IsOwnershipLost
    {
        get
        {
            // The library can return to Acquired after a failed extension. Never clear observed loss.
            if (!_lease.IsAcquired)
            {
                _lost = true;
                _timer.Dispose();
            }

            return _lost;
        }
    }

    private async Task MonitorAsync()
    {
        try
        {
            while (await _timer.WaitForNextTickAsync())
            {
                if (IsOwnershipLost)
                    break;
            }
        }
        finally
        {
            await _lease.DisposeAsync();
        }
    }

    public ValueTask DisposeAsync()
    {
        _timer.Dispose();
        return new ValueTask(_lifetime);
    }
}
