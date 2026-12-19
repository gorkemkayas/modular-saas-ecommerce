using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Locking;

namespace BuildingBlocks.Infrastructure.Locking;

internal sealed class RedisDistributedLockHandle : IManuallyRenewableDistributedLockHandle
{
    private readonly RedisDistributedLockService _service;
    private readonly DistributedLockKey _key;
    private readonly string _ownerToken;
    private readonly long _leaseMilliseconds;
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private volatile bool _ownershipLost;
    private bool _disposed;

    internal RedisDistributedLockHandle(
        RedisDistributedLockService service,
        DistributedLockKey key,
        string ownerToken,
        long leaseMilliseconds)
    {
        _service = service;
        _key = key;
        _ownerToken = ownerToken;
        _leaseMilliseconds = leaseMilliseconds;
    }

    public bool IsOwnershipLost => _ownershipLost;

    public async Task<bool> TryRenewAsync(
        CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();

            if (IsOwnershipLost)
                return false;

            var renewalStartedAt = Stopwatch.GetTimestamp();
            var renewed = await _service.TryRenewAsync(_key, _ownerToken, _leaseMilliseconds);
            if (!renewed)
            {
                _ownershipLost = true;
                return false;
            }

            // The reply confirms a past write and may arrive after its lease has expired.
            if (Stopwatch.GetElapsedTime(renewalStartedAt).TotalMilliseconds >= _leaseMilliseconds)
                throw new TimeoutException(
                    "The Redis lock renewal response arrived after the usable lease window.");

            return true;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _operationGate.WaitAsync();
        try
        {
            if (_disposed)
                return;

            _disposed = true;

            var released = await _service.TryReleaseAsync(_key, _ownerToken);
            if (!released)
                _ownershipLost = true;
        }
        finally
        {
            _operationGate.Release();
        }
    }
}
