using BuildingBlocks.Application.Abstractions.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class HybridCacheService(HybridCache hybridCache, IOptions<CacheJitterOptions> options) : ICacheService
{
    private readonly double _maxReduction = options.Value.JitterPercentage / 100d;

    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        CachePolicy policy,
        Func<CancellationToken, ValueTask<T>> factory,
        CancellationToken cancellationToken = default,
        IEnumerable<string>? tags = null)
    {
        ArgumentNullException.ThrowIfNull(policy);

        // Share the reduction across both layers to preserve the policy's TTL ordering.
        var reduction = _maxReduction == 0 ? 0 : Random.Shared.NextDouble() * _maxReduction;

        return hybridCache.GetOrCreateAsync(
            key,
            factory,
            new HybridCacheEntryOptions
            {
                LocalCacheExpiration = Shorten(policy.LocalExpiration, reduction),
                Expiration = Shorten(policy.DistributedExpiration, reduction)
            },
            tags: tags,
            cancellationToken: cancellationToken);
    }

    private static TimeSpan Shorten(TimeSpan ttl, double reduction) =>
        TimeSpan.FromTicks(ttl.Ticks - (long)(ttl.Ticks * reduction));

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        return hybridCache.RemoveAsync(key, cancellationToken);
    }

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        return hybridCache.RemoveByTagAsync(tag, cancellationToken);
    }
}
