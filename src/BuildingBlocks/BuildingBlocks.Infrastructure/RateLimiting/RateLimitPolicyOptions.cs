namespace BuildingBlocks.Infrastructure.RateLimiting;

public sealed class RateLimitPolicyOptions
{
    internal const long MaxBucketDurationMilliseconds = long.MaxValue / TimeSpan.TicksPerMillisecond;

    public int Capacity { get; set; }
    public double RefillTokensPerSecond { get; set; }
    public RateLimitScope? Scope { get; set; }
    public RateLimitFailureMode? FailureMode { get; set; }
}
