namespace BuildingBlocks.Application.Abstractions.Caching;

public sealed record CachePolicy
{
    public CachePolicy(TimeSpan localExpiration, TimeSpan distributedExpiration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(localExpiration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(distributedExpiration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localExpiration, distributedExpiration);

        LocalExpiration = localExpiration;
        DistributedExpiration = distributedExpiration;
    }

    public TimeSpan LocalExpiration { get; }
    public TimeSpan DistributedExpiration { get; }
}
