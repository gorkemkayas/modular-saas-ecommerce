namespace BuildingBlocks.Infrastructure.Locking;

public sealed class DistributedLockOptions
{
    public const string SectionName = "DistributedLocking";

    public string Provider { get; set; } = "RedisCluster";
    public RedLockNetOptions RedLockNet { get; set; } = new();

    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan AcquisitionTimeout { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromMilliseconds(25);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);
}