using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class CachePolicyTests
{
    [TestMethod]
    [DataRow(0, 10)]
    [DataRow(1, 0)]
    [DataRow(-1, 10)]
    [DataRow(11, 10)]
    public void Constructor_RejectsInvalidExpirations(int localSeconds, int distributedSeconds)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new CachePolicy(TimeSpan.FromSeconds(localSeconds), TimeSpan.FromSeconds(distributedSeconds)));
    }

    [TestMethod]
    [DataRow(5, 60)]
    [DataRow(20, 300)]
    public async Task GetOrCreateAsync_PassesEntryExpirationsToHybridCache(int localSeconds, int distributedSeconds)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(ConfigurationWithJitter("0"));
        var hybrid = new Mock<HybridCache>();
        services.AddSingleton(hybrid.Object);
        await using var provider = services.BuildServiceProvider();

        var policy = new CachePolicy(TimeSpan.FromSeconds(localSeconds), TimeSpan.FromSeconds(distributedSeconds));
        Func<CancellationToken, ValueTask<int>> factory = _ => ValueTask.FromResult(42);
        await provider.GetRequiredService<ICacheService>().GetOrCreateAsync("key", policy, factory);

        hybrid.Verify(cache => cache.GetOrCreateAsync(
            "key", factory,
            It.IsAny<Func<Func<CancellationToken, ValueTask<int>>, CancellationToken, ValueTask<int>>>(),
            It.Is<HybridCacheEntryOptions>(o => o.LocalCacheExpiration == policy.LocalExpiration
                && o.Expiration == policy.DistributedExpiration),
            null, CancellationToken.None), Times.Once);
    }

    [TestMethod]
    [DataRow("-1")]
    [DataRow("21")]
    public void Startup_RejectsInvalidJitter(string percentage)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(ConfigurationWithJitter(percentage));
        using var provider = services.BuildServiceProvider();

        var exception = Assert.ThrowsExactly<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.AreEqual(typeof(CacheJitterOptions), exception.OptionsType);
    }

    [TestMethod]
    [DataRow(null, 10)]
    [DataRow("5", 5)]
    [DataRow("20", 20)]
    public async Task Jitter_ShortensBothLayersBySameBoundedRatio(string? configured, int maximum)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(configured is null
            ? new ConfigurationBuilder().Build()
            : ConfigurationWithJitter(configured));
        var hybrid = new Mock<HybridCache>();
        services.AddSingleton(hybrid.Object);
        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<ICacheService>();
        Assert.AreEqual(maximum, provider.GetRequiredService<IOptions<CacheJitterOptions>>().Value.JitterPercentage);

        var policy = new CachePolicy(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(300));
        var minimumFactor = 1 - maximum / 100d;
        var durations = new HashSet<TimeSpan>();
        for (var i = 0; i < 16; i++)
        {
            await cache.GetOrCreateAsync($"key-{i}", policy, _ => ValueTask.FromResult(42));
            var entry = hybrid.Invocations.Last().Arguments.OfType<HybridCacheEntryOptions>().Single();
            var local = entry.LocalCacheExpiration!.Value;
            var distributed = entry.Expiration!.Value;
            Assert.IsTrue(local >= policy.LocalExpiration * minimumFactor && local <= policy.LocalExpiration);
            Assert.IsTrue(distributed >= policy.DistributedExpiration * minimumFactor && distributed <= policy.DistributedExpiration);
            // The distributed TTL is ten times the local TTL, allowing for tick truncation.
            Assert.IsLessThan(10L, Math.Abs(local.Ticks * 10 - distributed.Ticks));
            durations.Add(distributed);
        }
        Assert.IsGreaterThan(1, durations.Count);

        var minimum = new CachePolicy(TimeSpan.FromTicks(1), TimeSpan.FromTicks(1));
        await cache.GetOrCreateAsync("minimum", minimum, _ => ValueTask.FromResult(42));
        var tiny = hybrid.Invocations.Last().Arguments.OfType<HybridCacheEntryOptions>().Single();
        Assert.AreEqual(TimeSpan.FromTicks(1), tiny.LocalCacheExpiration);
        Assert.AreEqual(tiny.LocalCacheExpiration, tiny.Expiration);
    }

    private static IConfiguration ConfigurationWithJitter(string percentage) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:JitterPercentage"] = percentage
        }).Build();

    [TestMethod]
    public async Task GetOrCreateAsync_CancelsRunningFactory_WhenOnlyCallerCancels()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(new ConfigurationBuilder().Build());
        await using var provider = services.BuildServiceProvider();
        using var caller = new CancellationTokenSource();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);

        async ValueTask<int> LoadAsync(CancellationToken token)
        {
            started.SetResult(token);
            await Task.Delay(timeout + timeout, token);
            return 42;
        }

        var policy = new CachePolicy(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));
        var request = provider.GetRequiredService<ICacheService>()
            .GetOrCreateAsync("cancel", policy, LoadAsync, caller.Token).AsTask();
        var factoryToken = await started.Task.WaitAsync(timeout);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = factoryToken.Register(() => cancelled.TrySetResult());

        await caller.CancelAsync();
        await cancelled.Task.WaitAsync(timeout);
        await Assert.ThrowsAsync<OperationCanceledException>(() => request.WaitAsync(timeout));
    }
}
