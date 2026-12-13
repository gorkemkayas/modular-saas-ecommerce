using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class CacheTagTests
{
    [TestMethod]
    public async Task ColdRead_RejectsOlderEntry_WhenTagMetadataArrivesAfterPayload()
    {
        const string tag = "catalog:tenant:1:products";
        const string key = "catalog:tenant:1:product:42";
        var policy = new CachePolicy(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        var entries = new Dictionary<string, byte[]>();
        var backend = new Mock<IDistributedCache>();
        backend.Setup(x => x.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()))
            .Callback<string, byte[], DistributedCacheEntryOptions, CancellationToken>(
                (name, data, _, _) => entries[name] = data.ToArray())
            .Returns(Task.CompletedTask);

        var releaseTag = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<byte[]?> ReadAsync(string name, CancellationToken token)
        {
            if (!entries.TryGetValue(name, out var data))
                return null;
            if (name.EndsWith(tag, StringComparison.Ordinal))
                await releaseTag.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            return data;
        }
        backend.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>(ReadAsync);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(backend.Object);
        services.AddCachingInfrastructure(new ConfigurationBuilder().Build());
        await using var writer = services.BuildServiceProvider();
        var cache = writer.GetRequiredService<ICacheService>();
        await cache.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("old"), tags: [tag]);
        await cache.RemoveByTagAsync(tag);

        // The payload is available immediately, but the tag lookup is still pending.
        await using var reader = services.BuildServiceProvider();
        var read = reader.GetRequiredService<ICacheService>()
            .GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("fresh"), tags: [tag]);
        var wasPending = !read.IsCompleted;
        releaseTag.SetResult();
        Assert.IsTrue(wasPending);
        Assert.AreEqual("fresh", await read);
    }
}
