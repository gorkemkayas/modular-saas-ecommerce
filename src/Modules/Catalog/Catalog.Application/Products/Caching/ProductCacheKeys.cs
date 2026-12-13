using BuildingBlocks.Application.Abstractions.Caching;

namespace Catalog.Application.Products.Caching;

public sealed class ProductCacheKeys(CacheKey cacheKey)
{
    public string Detail(Guid storeId, Guid productId)
    {
        return cacheKey.ForTenantResource(
            module: "catalog",
            schemaVersion: 1,
            tenantId: storeId,
            resource:"product-detail",
            resourceId: productId);
    }
}