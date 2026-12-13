using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Caching;
using Catalog.Application.Products.Caching;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    [TestMethod]
    public async Task DefaultJitter_SpreadsRedisExpirationsWithinTenPercent()
    {
        await using var provider = BuildProvider("00:00:30", "00:05:00");
        var cache = provider.GetRequiredService<ICacheService>();
        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var policy = provider.GetRequiredService<CatalogCachePolicies>().ProductDetail;
        var keys = provider.GetRequiredService<ProductCacheKeys>();
        var tenant = Guid.NewGuid();
        var shortestUpperBound = TimeSpan.MaxValue;
        var longestLowerBound = TimeSpan.Zero;

        for (var i = 0; i < 16; i++)
        {
            var key = keys.Detail(tenant, Guid.NewGuid());
            var timer = Stopwatch.StartNew();
            await cache.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("product"));
            await WaitUntilAsync(() => redis.KeyExistsAsync(key));
            var remaining = await redis.KeyTimeToLiveAsync(key);
            Assert.IsNotNull(remaining);

            // Allow for elapsed time and whole-second rounding by the Redis provider.
            var upperBound = remaining.Value + timer.Elapsed + TimeSpan.FromSeconds(1);
            Assert.IsTrue(upperBound >= TimeSpan.FromSeconds(270));
            Assert.IsTrue(remaining.Value <= policy.DistributedExpiration);
            if (upperBound < shortestUpperBound)
                shortestUpperBound = upperBound;
            if (remaining.Value > longestLowerBound)
                longestLowerBound = remaining.Value;
        }

        Assert.IsTrue(shortestUpperBound < longestLowerBound,
            "At least two Redis TTLs should differ beyond measurement and rounding uncertainty.");
    }
}
