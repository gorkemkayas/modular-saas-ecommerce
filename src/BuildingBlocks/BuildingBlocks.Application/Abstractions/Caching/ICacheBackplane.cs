namespace BuildingBlocks.Application.Abstractions.Caching;

public interface ICacheBackplane
{
    ValueTask PublishAsync(
        CacheInvalidationMessage message,
        CancellationToken cancellationToken = default);
}