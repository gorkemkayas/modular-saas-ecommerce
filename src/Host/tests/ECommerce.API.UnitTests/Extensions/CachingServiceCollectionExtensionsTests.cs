using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Application.Abstractions.Locking;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ECommerce.API.UnitTests.Extensions;

[TestClass]
public sealed class CachingServiceCollectionExtensionsTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AddCachingInfrastructure_RegistersRedisDependenciesOnlyWhenEnabled(bool redisEnabled)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Caching:Redis:Enabled"] = redisEnabled.ToString()
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var redisChecks = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations.Where(check => check.Name == "redis").ToArray();
        var redisConnections = services
            .Where(service => service.ServiceType == typeof(IConnectionMultiplexer))
            .ToArray();
        var lockServices = services
            .Where(service => service.ServiceType == typeof(IDistributedLockService))
            .ToArray();

        Assert.HasCount(redisEnabled ? 1 : 0, redisChecks);
        Assert.HasCount(redisEnabled ? 1 : 0, redisConnections);
        Assert.HasCount(redisEnabled ? 1 : 0, lockServices);

        if (redisEnabled)
        {
            CollectionAssert.Contains(redisChecks[0].Tags.ToArray(), "redis");
            Assert.AreEqual(HealthStatus.Degraded, redisChecks[0].FailureStatus);
            Assert.AreEqual(ServiceLifetime.Singleton, redisConnections[0].Lifetime);
            Assert.AreEqual(ServiceLifetime.Singleton, lockServices[0].Lifetime);
        }
    }

    [TestMethod]
    public async Task GetOrCreateAsync_ReusesCachedValue_WhenRedisIsDisabled()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Caching:Redis:Enabled"] = "false"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(configuration);

        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<ICacheService>();

        const string key = "test:product:42";
        var factoryCalls = 0;

        ValueTask<string> LoadProductAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            factoryCalls++;
            return ValueTask.FromResult("Sample product");
        }

        var policy = new CachePolicy(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        var first = await cache.GetOrCreateAsync(key, policy, LoadProductAsync);
        Assert.AreEqual("Sample product", first);
        Assert.AreEqual(1, factoryCalls);

        var second = await cache.GetOrCreateAsync(key, policy, LoadProductAsync);
        Assert.AreEqual(first, second);
        Assert.AreEqual(1, factoryCalls);
    }
}
