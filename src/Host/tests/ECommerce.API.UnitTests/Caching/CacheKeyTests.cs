using BuildingBlocks.Application.Abstractions.Caching;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class CacheKeyTests
{
    [TestMethod]
    public void ForTenant_SeparatesSameCategoryIdAcrossTenants()
    {
        var firstTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var secondTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var categoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var cacheKey = new CacheKey("test");
        var firstKey = cacheKey.ForTenantResource(
            "catalog", 1, firstTenantId, "category", categoryId);
        var secondKey = cacheKey.ForTenantResource(
            "catalog", 1, secondTenantId, "category", categoryId);

        Assert.AreEqual(
            "ecommerce:test:catalog:v1:tenant:11111111-1111-1111-1111-111111111111:category:aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            firstKey);
        Assert.AreNotEqual(firstKey, secondKey);
    }

    [TestMethod]
    public void ForTenantResource_SeparatesSameResourceAcrossModules()
    {
        var tenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var resourceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var cacheKey = new CacheKey("test");
        var catalogKey = cacheKey.ForTenantResource(
            "catalog", 1, tenantId, "product", resourceId);
        var pricingKey = cacheKey.ForTenantResource(
            "pricing", 1, tenantId, "product", resourceId);

        Assert.AreNotEqual(catalogKey, pricingKey);
    }
}
