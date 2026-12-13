using BuildingBlocks.Application.Abstractions.Caching;

namespace Catalog.Application.Caching;

public sealed record CatalogCachePolicies(
    CachePolicy ProductDetail,
    CachePolicy CategoryTree);
