using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Catalog.Application.Caching;
using Catalog.Application.Products.Caching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    [TestMethod]
    public async Task InvalidateAsync_RemovesSharedAndRemoteProductOnlyForTargetStore()
    {
        var environment = Guid.NewGuid().ToString("N");
        await using var writer = BuildProvider("00:01:00", "00:05:00", environment);
        await using var reader = BuildProvider("00:01:00", "00:05:00", environment);
        var services = reader.GetServices<IHostedService>().ToArray();
        var redis = writer.GetRequiredService<IConnectionMultiplexer>();
        var db = redis.GetDatabase();
        var channel = writer.GetRequiredService<CacheBackplaneContext>().ChannelName;
        var memory = reader.GetRequiredService<IMemoryCache>();
        var cache = reader.GetRequiredService<ICacheService>();
        var keys = reader.GetRequiredService<ProductCacheKeys>();
        var product = Guid.NewGuid();
        var target = keys.Detail(Guid.NewGuid(), product);
        var other = keys.Detail(Guid.NewGuid(), product);
        var policy = reader.GetRequiredService<CatalogCachePolicies>().ProductDetail;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        foreach (var service in services)
            await service.StartAsync(timeout.Token);
        try
        {
            await WaitUntilAsync(async () =>
            {
                var counts = (RedisResult[]?)await db.ExecuteAsync("PUBSUB", "NUMSUB", channel);
                return counts is { Length: 2 } && (long)counts[1] == 1;
            });
            await cache.GetOrCreateAsync(target, policy, _ => ValueTask.FromResult("old"));
            await cache.GetOrCreateAsync(other, policy, _ => ValueTask.FromResult("other"));
            await WaitUntilAsync(async () => await db.KeyExistsAsync(target) && await db.KeyExistsAsync(other));
            Assert.IsTrue(memory.TryGetValue(target, out _));

            await writer.GetRequiredService<IDistributedCacheInvalidator>().InvalidateAsync(target, timeout.Token);

            Assert.IsFalse(await db.KeyExistsAsync(target));
            await WaitUntilAsync(() => Task.FromResult(!memory.TryGetValue(target, out _)));
            Assert.IsTrue(memory.TryGetValue(other, out _));
            Assert.IsTrue(await db.KeyExistsAsync(other));
            Assert.AreEqual("new", await cache.GetOrCreateAsync(target, policy, _ => ValueTask.FromResult("new")));
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            foreach (var service in services.Reverse())
                await service.StopAsync(shutdown.Token);
        }
    }
}
