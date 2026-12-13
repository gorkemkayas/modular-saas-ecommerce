namespace BuildingBlocks.Infrastructure.Caching;

public sealed class CacheJitterOptions
{
    public const string SectionName = "Caching";
    public int JitterPercentage { get; set; } = 10;
}
