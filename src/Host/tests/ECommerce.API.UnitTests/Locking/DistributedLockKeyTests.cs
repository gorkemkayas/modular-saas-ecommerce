using BuildingBlocks.Application.Abstractions.Locking;

namespace ECommerce.API.UnitTests.Locking;

[TestClass]
public sealed class DistributedLockKeyTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ResourceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [TestMethod]
    public void ForTenantResource_ProducesSameKeyForSameInputs()
    {
        var firstKey = DistributedLockKey.ForTenantResource(
            "Test", "Catalog", TenantId, "Report", ResourceId);
        var secondKey = DistributedLockKey.ForTenantResource(
            "Test", "Catalog", TenantId, "Report", ResourceId);

        Assert.AreEqual(
            "ecommerce:test:lock:catalog:tenant:11111111-1111-1111-1111-111111111111:report:aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            firstKey.Value);
        Assert.AreEqual(firstKey.Value, secondKey.Value);
    }

    [TestMethod]
    public void ForTenantResource_SeparatesSameResourceAcrossTenants()
    {
        var otherTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var firstKey = DistributedLockKey.ForTenantResource(
            "test", "catalog", TenantId, "report", ResourceId);
        var secondKey = DistributedLockKey.ForTenantResource(
            "test", "catalog", otherTenantId, "report", ResourceId);

        Assert.AreNotEqual(firstKey.Value, secondKey.Value);
    }

    [TestMethod]
    public void ForTenantResource_SeparatesSameResourceAcrossModules()
    {
        var catalogKey = DistributedLockKey.ForTenantResource(
            "test", "catalog", TenantId, "report", ResourceId);
        var pricingKey = DistributedLockKey.ForTenantResource(
            "test", "pricing", TenantId, "report", ResourceId);

        Assert.AreNotEqual(catalogKey.Value, pricingKey.Value);
    }
}
