namespace BuildingBlocks.Application.Abstractions.RateLimiting;

public abstract record RateLimitResult
{
    private RateLimitResult() { }

    public sealed record Allowed : RateLimitResult;

    public sealed record Rejected(TimeSpan RetryAfter) : RateLimitResult;

    public sealed record Unavailable : RateLimitResult;
}