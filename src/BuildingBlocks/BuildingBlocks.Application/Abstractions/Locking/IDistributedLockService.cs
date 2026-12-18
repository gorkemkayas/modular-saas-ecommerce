namespace BuildingBlocks.Application.Abstractions.Locking;

public interface IDistributedLockService
{
    Task<IDistributedLockHandle?> TryAcquireAsync(
        DistributedLockKey key,
        CancellationToken cancellationToken = default);
}