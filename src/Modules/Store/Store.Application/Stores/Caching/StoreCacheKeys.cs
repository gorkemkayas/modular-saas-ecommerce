using BuildingBlocks.Application.Abstractions.Caching;

namespace Store.Application.Stores.Caching;

public sealed class StoreCacheKeys(CacheKey cacheKey)
{
    public string AdminStoreInfo(Guid tenantId)
    {
        return cacheKey.ForTenantCollection(
            module: "store",
            schemaVersion: 1,
            tenantId: tenantId,
            resource: "admin-store-info");
    }
}
