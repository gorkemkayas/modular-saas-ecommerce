namespace BuildingBlocks.Application.Abstractions.Locking;

public interface IDistributedLockHandle : IAsyncDisposable
{
    /// <summary>Reports whether this handle has detected ownership loss.</summary>
    bool IsOwnershipLost { get; }
}
