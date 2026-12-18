namespace BuildingBlocks.Application.Abstractions.Locking;

public interface IDistributedLockHandle : IAsyncDisposable
{
    /// <summary>Reports whether this handle has detected ownership loss.</summary>
    bool IsOwnershipLost { get; }

    /// <summary>Attempts to renew the lease while the handle's ownership can be verified.</summary>
    /// <exception cref="TimeoutException">
    /// The renewal response arrived too late to rely on the lease. The caller should stop relying on it.
    /// </exception>
    Task<bool> TryRenewAsync(
        CancellationToken cancellationToken = default);
}
