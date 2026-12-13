using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Caching;
using Catalog.Application.Products.Caching;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RemoveByTag_InvalidatesBothEntriesOnlyForTargetTenant(bool useColdReader)
    {
        await using var writer = BuildProvider("00:01:00", "00:05:00");
        var cache = writer.GetRequiredService<ICacheService>();
        var policy = writer.GetRequiredService<CatalogCachePolicies>().ProductDetail;
        var keys = writer.GetRequiredService<ProductCacheKeys>();
        var tags = writer.GetRequiredService<CacheKey>();
        var redis = writer.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var first = keys.Detail(tenant, productId);
        var second = keys.Detail(tenant, Guid.NewGuid());
        var other = keys.Detail(otherTenant, productId);
        var tag = tags.ForTenantCollection("catalog", 1, tenant, "products");
        var otherTag = tags.ForTenantCollection("catalog", 1, otherTenant, "products");

        ValueTask<string> ReadAsync(ICacheService service, string key, string group, string sourceValue) =>
            service.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult(sourceValue), tags: [group]);

        Assert.AreEqual("first", await ReadAsync(cache, first, tag, "first"));
        Assert.AreEqual("second", await ReadAsync(cache, second, tag, "second"));
        Assert.AreEqual("other", await ReadAsync(cache, other, otherTag, "other"));
        await WaitUntilAsync(async () => await redis.KeyExistsAsync(first)
            && await redis.KeyExistsAsync(second) && await redis.KeyExistsAsync(other));

        await cache.RemoveByTagAsync(tag);

        await using var coldReader = useColdReader ? BuildProvider("00:01:00", "00:05:00") : null;
        var reader = coldReader?.GetRequiredService<ICacheService>() ?? cache;
        Assert.AreEqual("new first", await ReadAsync(reader, first, tag, "new first"));
        Assert.AreEqual("new second", await ReadAsync(reader, second, tag, "new second"));
        Assert.AreEqual("other", await ReadAsync(reader, other, otherTag, "unexpected miss"));
    }
}
