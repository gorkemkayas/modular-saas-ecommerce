namespace BuildingBlocks.Infrastructure.Caching;

public sealed class CacheBackplaneContext
{
    public CacheBackplaneContext(string environmentName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(environmentName);

        InstanceId = Guid.NewGuid();
        ChannelName = $"ecommerce:{environmentName}:cache:invalidation:v1";
    }

    public Guid InstanceId { get; }
    public string ChannelName { get; }
}
