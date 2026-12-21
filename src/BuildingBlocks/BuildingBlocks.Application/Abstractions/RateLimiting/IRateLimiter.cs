namespace BuildingBlocks.Application.Abstractions.RateLimiting;

public interface IRateLimiter
{
    Task<RateLimitResult> TryAcquireAsync(
        RateLimitRequest request,
        CancellationToken cancellationToken = default);
}