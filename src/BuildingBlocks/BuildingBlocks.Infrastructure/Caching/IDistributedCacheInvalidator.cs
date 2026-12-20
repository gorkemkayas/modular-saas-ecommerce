namespace BuildingBlocks.Infrastructure.Caching;

/// <summary>Completes only after key removal and backplane publication succeed.</summary>
public interface IDistributedCacheInvalidator
{
    ValueTask InvalidateAsync(string key, CancellationToken cancellationToken);
}
