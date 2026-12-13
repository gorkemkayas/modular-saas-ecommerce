using System.Diagnostics;
using System.Text.Json;
using Catalog.Application.Abstractions.Queries;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.DTOs;
using Catalog.Application.Products.Queries.GetProductById;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("PerformanceBaseline")]
    [DoNotParallelize]
    public async Task ProductDetail_MeasuresEquivalentDatabaseRedisAndMemoryReads()
    {
        await using var provider = BuildProvider("00:00:30", "00:05:00");
        var product = await SeedProductAsync(provider);
        var query = new GetProductByIdQuery(product.StoreId, product.Id);
        var key = provider.GetRequiredService<ProductCacheKeys>().Detail(product.StoreId, product.Id);
        var counter = provider.GetRequiredService<ReadCounter>();
        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var memory = provider.GetRequiredService<IMemoryCache>();
        await using var scope = provider.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<IProductReadService>();
        var handler = scope.ServiceProvider.GetRequiredService<GetProductByIdQueryHandler>();
        var token = TestContext.CancellationToken;
        Task<ProductDto?> Direct() => database.GetByIdAsync(product.StoreId, product.Id, token);
        Task<ProductDto?> Cached() => handler.Handle(query, token);

        var expected = await Direct();
        Assert.IsNotNull(expected);
        var expectedJson = JsonSerializer.Serialize(expected);
        await MeasureAsync("PostgreSQL", Direct, expectSql: true);
        Assert.AreEqual(expectedJson, JsonSerializer.Serialize(await Cached()));
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));

        // Evict only L1 before each timed read. A database fallback fails the SQL check.
        await MeasureAsync("Redis L2", Cached, () =>
        {
            Assert.IsTrue(memory.TryGetValue(key, out _));
            memory.Remove(key);
            Assert.IsFalse(memory.TryGetValue(key, out _));
        });

        // Keep the final promoted L1 entry and remove its Redis copy.
        Assert.IsTrue(await redis.KeyDeleteAsync(key));
        await MeasureAsync("Memory L1", Cached);
        Assert.IsFalse(await redis.KeyExistsAsync(key));

        async Task MeasureAsync(string layer, Func<Task<ProductDto?>> read, Action? prepare = null, bool expectSql = false)
        {
            const int warmup = 20;
            const int samples = 200;
            var durations = new double[samples];
            var before = 0;
            for (var i = -warmup; i < samples; i++)
            {
                prepare?.Invoke();
                if (i == 0)
                    before = counter.Count;

                var start = Stopwatch.GetTimestamp();
                var result = await read();
                var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;

                Assert.AreEqual(expectedJson, JsonSerializer.Serialize(result));
                if (i >= 0)
                    durations[i] = elapsed;
            }

            var selects = counter.Count - before;
            if (!expectSql)
                Assert.AreEqual(0, selects);
            else
                Assert.IsGreaterThanOrEqualTo(samples, selects);

            Array.Sort(durations);
            TestContext.WriteLine($"{layer} n={samples} mean={durations.Average():F2} us " +
                $"p50={durations[samples / 2 - 1]:F2} us p95={durations[samples * 95 / 100 - 1]:F2} us " +
                $"SELECTs={selects}");
        }
    }
}
