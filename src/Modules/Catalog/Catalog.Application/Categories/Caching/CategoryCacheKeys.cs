using BuildingBlocks.Application.Abstractions.Caching;

namespace Catalog.Application.Categories.Caching;

public sealed class CategoryCacheKeys(CacheKey cacheKey)
{
    public string Tree(Guid storeId)
    {
        return cacheKey.ForTenantCollection(
            module: "catalog",
            schemaVersion: 1,
            tenantId: storeId,
            resource: "category-tree");
    }
}