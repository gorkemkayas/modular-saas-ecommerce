using BuildingBlocks.Application.Abstractions.Caching;
using Microsoft.Extensions.Caching.Hybrid;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class HybridCacheService(HybridCache hybridCache) : ICacheService
{
    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        CachePolicy policy,
        Func<CancellationToken, ValueTask<T>> factory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);

        return hybridCache.GetOrCreateAsync(
            key,
            factory,
            new HybridCacheEntryOptions
            {
                LocalCacheExpiration = policy.LocalExpiration,
                Expiration = policy.DistributedExpiration
            },
            cancellationToken: cancellationToken);
    }
}