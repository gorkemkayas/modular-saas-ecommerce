namespace Catalog.Infrastructure.Options;

internal sealed class ProductDetailCacheOptions
{
    public const string SectionName = "Caching:Policies:Catalog:ProductDetail";

    public TimeSpan LocalExpiration { get; set; }
    public TimeSpan DistributedExpiration { get; set; }
}
