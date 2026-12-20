using BuildingBlocks.Application.Abstractions.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class HybridCacheService(
    HybridCache hybridCache,
    IOptions<CacheJitterOptions> options,
    ILogger<HybridCacheService> logger,
    ICacheBackplane? backplane = null,
    CacheBackplaneContext? backplaneContext = null) : ICacheService, IDistributedCacheInvalidator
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

    async ValueTask IDistributedCacheInvalidator.InvalidateAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();
        if (backplane is null || backplaneContext is null)
            throw new InvalidOperationException("Distributed invalidation requires a configured cache backplane.");

        await hybridCache.RemoveAsync(key, cancellationToken);
        await backplane.PublishAsync(CreateMessage(backplaneContext, CacheInvalidationKind.Key, key), cancellationToken);
    }

    public async ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        // Command handlers have already committed. The durable receiver uses the strict path above.
        try
        {
            await hybridCache.RemoveAsync(key, cancellationToken);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            logger.LogWarning("Immediate cache removal failed after commit. Failure type: {FailureType}.",
                exception.GetType().Name);
            return;
        }

        await PublishInvalidationAsync(CacheInvalidationKind.Key, key, cancellationToken);
    }

    public async ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        await hybridCache.RemoveByTagAsync(tag, cancellationToken);
        await PublishInvalidationAsync(CacheInvalidationKind.Tag, tag, cancellationToken);
    }

    private async ValueTask PublishInvalidationAsync(
        CacheInvalidationKind kind,
        string target,
        CancellationToken cancellationToken)
    {
        if (backplane is null || backplaneContext is null)
            return;

        var message = CreateMessage(backplaneContext, kind, target);

        try
        {
            await backplane.PublishAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Waiting for cache invalidation publication was canceled for message {MessageId} ({Kind}). " +
                "The publication outcome is unknown.",
                message.MessageId,
                message.Kind);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            logger.LogWarning(
                "Redis did not confirm cache invalidation publication for message {MessageId} ({Kind}). " +
                "Failure type: {FailureType}.",
                message.MessageId,
                message.Kind,
                exception.GetType().Name);
        }
    }

    private static CacheInvalidationMessage CreateMessage(
        CacheBackplaneContext context, CacheInvalidationKind kind, string target) =>
        new(SchemaVersion: 1, MessageId: Guid.NewGuid(), OriginInstanceId: context.InstanceId,
            Kind: kind, Target: target);
}
