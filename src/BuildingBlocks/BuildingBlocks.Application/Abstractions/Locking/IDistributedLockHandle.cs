namespace BuildingBlocks.Application.Abstractions.Locking;

public interface IDistributedLockHandle : IAsyncDisposable
{
    bool IsOwnershipLost { get;}

    Task<bool> TryRenewAsync(
        CancellationToken cancellationToken = default);
}