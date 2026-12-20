using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class DistributedCacheInvalidatorTests
{
    [TestMethod]
    public async Task InvalidateAsync_RetryPublishesAgainEvenAfterLocalRemoval()
    {
        var backplane = new Mock<ICacheBackplane>(MockBehavior.Strict);
        await using var provider = BuildProvider(backplane.Object);
        var cache = provider.GetRequiredService<ICacheService>();
        var invalidator = provider.GetRequiredService<IDistributedCacheInvalidator>();
        var origin = provider.GetRequiredService<CacheBackplaneContext>().InstanceId;
        var policy = new CachePolicy(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2));
        await cache.GetOrCreateAsync("key", policy, _ => ValueTask.FromResult("old"));

        backplane.SetupSequence(x => x.PublishAsync(
                It.Is<CacheInvalidationMessage>(m => m.OriginInstanceId == origin &&
                    m.Kind == CacheInvalidationKind.Key && m.Target == "key"), CancellationToken.None))
            .Throws(new TimeoutException())
            .Returns(ValueTask.CompletedTask);

        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            invalidator.InvalidateAsync("key", CancellationToken.None).AsTask());
        Assert.AreEqual("fresh", await cache.GetOrCreateAsync("key", policy, _ => ValueTask.FromResult("fresh")));
        await invalidator.InvalidateAsync("key", CancellationToken.None);
        backplane.Verify(x => x.PublishAsync(It.IsAny<CacheInvalidationMessage>(), CancellationToken.None), Times.Exactly(2));
    }

    [TestMethod]
    public async Task InvalidateAsync_WaitsForPublicationAndPropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var backplane = new Mock<ICacheBackplane>(MockBehavior.Strict);
        backplane.Setup(x => x.PublishAsync(It.IsAny<CacheInvalidationMessage>(), cancellation.Token))
            .Returns(() => new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan, cancellation.Token)));
        await using var provider = BuildProvider(backplane.Object);
        var invalidator = provider.GetRequiredService<IDistributedCacheInvalidator>();

        var pending = invalidator.InvalidateAsync("key", cancellation.Token).AsTask();
        Assert.IsFalse(pending.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        backplane.VerifyAll();
    }

    [TestMethod]
    public async Task InvalidateAsync_MissingBackplaneCannotReportSuccess()
    {
        await using var provider = BuildProvider();
        var invalidator = provider.GetRequiredService<IDistributedCacheInvalidator>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            invalidator.InvalidateAsync("key", CancellationToken.None).AsTask());
    }

    [TestMethod]
    public async Task RemoveAsync_OrdinaryPostCommitPublicationRemainsBestEffort()
    {
        var backplane = new Mock<ICacheBackplane>(MockBehavior.Strict);
        backplane.Setup(x => x.PublishAsync(It.IsAny<CacheInvalidationMessage>(), CancellationToken.None))
            .Throws(new TimeoutException());
        await using var provider = BuildProvider(backplane.Object);
        await provider.GetRequiredService<ICacheService>().RemoveAsync("key");
        backplane.VerifyAll();
    }

    [TestMethod]
    public async Task RemovalTimeout_OnlyFailsTheDurablePathAndDoesNotPublish()
    {
        var cache = new Mock<HybridCache>(MockBehavior.Strict);
        cache.Setup(x => x.RemoveAsync("key", CancellationToken.None)).Throws(new TimeoutException());
        var backplane = new Mock<ICacheBackplane>(MockBehavior.Strict);
        await using var provider = BuildProvider(backplane.Object, cache.Object);
        await provider.GetRequiredService<ICacheService>().RemoveAsync("key");
        var invalidator = provider.GetRequiredService<IDistributedCacheInvalidator>();
        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            invalidator.InvalidateAsync("key", CancellationToken.None).AsTask());
        cache.Verify(x => x.RemoveAsync("key", CancellationToken.None), Times.Exactly(2));
        backplane.VerifyNoOtherCalls();
    }

    private static ServiceProvider BuildProvider(ICacheBackplane? backplane = null, HybridCache? cache = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(new ConfigurationBuilder().Build());
        if (cache is not null)
            services.AddSingleton(cache);
        if (backplane is not null)
        {
            services.AddSingleton(backplane);
            services.AddSingleton(new CacheBackplaneContext("test"));
        }

        return services.BuildServiceProvider();
    }
}
