namespace Store.Infrastructure.Options;

public sealed class AdminStoreInfoCacheOptions
{
    public const string SectionName = "Caching:Policies:Store:AdminStoreInfo";

    public TimeSpan LocalExpiration { get; set; }
    public TimeSpan DistributedExpiration { get; set; }
}