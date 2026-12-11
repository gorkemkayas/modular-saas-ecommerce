using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
        services.AddCachingInfrastructure(new ConfigurationBuilder().Build());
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
