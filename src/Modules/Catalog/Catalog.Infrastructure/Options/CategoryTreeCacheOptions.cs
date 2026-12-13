namespace Catalog.Infrastructure.Options;

internal sealed class CategoryTreeCacheOptions
{
    public const string SectionName = "Caching:Policies:Catalog:CategoryTree";

    public TimeSpan LocalExpiration { get; set; }
    public TimeSpan DistributedExpiration { get; set; }
}