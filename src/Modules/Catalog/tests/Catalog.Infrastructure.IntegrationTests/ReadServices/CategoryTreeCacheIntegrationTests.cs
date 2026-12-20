using System.Text.Json;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Categories.Commands.ActivateCategory;
using Catalog.Application.Categories.Commands.ChangeCategoryParent;
using Catalog.Application.Categories.Commands.CreateCategory;
using Catalog.Application.Categories.Commands.DeactivateCategory;
using Catalog.Application.Categories.Commands.UpdateCategory;
using Catalog.Application.Categories.Queries.GetCategoryTree;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using StackExchange.Redis;
using Subscription.Contracts;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    [TestMethod]
    public async Task CategoryTree_ReadsFromBothCacheLayersAndIsolatesStores()
    {
        await using var writer = BuildProvider("00:01:00", "00:05:00");
        await using var reader = BuildProvider("00:01:00", "00:05:00");
        var storeId = Guid.NewGuid();
        var otherStoreId = Guid.NewGuid();
        var categoryId = await SendAsync(writer, NewCategory(storeId, "Keyboards", "keyboards"));
        var otherCategoryId = await SendAsync(writer, NewCategory(otherStoreId, "Monitors", "monitors"));
        var query = new GetCategoryTreeQuery(storeId);
        var redis = writer.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var key = writer.GetRequiredService<CategoryCacheKeys>().Tree(storeId);
        var writerReads = writer.GetRequiredService<ReadCounter>();
        var readerReads = reader.GetRequiredService<ReadCounter>();

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        var beforeMiss = writerReads.Count;
        Assert.AreEqual(categoryId, (await SendAsync(writer, query)).Single().Id);
        Assert.IsGreaterThan(beforeMiss, writerReads.Count);
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));

        Assert.AreEqual(categoryId, (await SendAsync(reader, query)).Single().Id);
        Assert.AreEqual(0, readerReads.Count);

        Assert.IsTrue(await redis.KeyDeleteAsync(key));
        Assert.AreEqual(categoryId, (await SendAsync(reader, query)).Single().Id);
        Assert.AreEqual(0, readerReads.Count);
        Assert.IsFalse(await redis.KeyExistsAsync(key));

        var otherTree = await SendAsync(reader, new GetCategoryTreeQuery(otherStoreId));
        Assert.AreEqual(otherCategoryId, otherTree.Single().Id);
        Assert.AreEqual(otherStoreId, otherTree.Single().StoreId);
    }

    [TestMethod]
    public async Task CategoryTree_InvalidatesCachedEmptyTreeAndReflectsAllCategoryWrites()
    {
        await using var provider = BuildProvider("00:01:00", "00:05:00");
        var storeId = Guid.NewGuid();
        var query = new GetCategoryTreeQuery(storeId);
        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var key = provider.GetRequiredService<CategoryCacheKeys>().Tree(storeId);

        Assert.IsEmpty(await SendAsync(provider, query));
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        var parentId = await SendAsync(provider, NewCategory(storeId, "Accessories", "accessories"));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.AreEqual(parentId, (await SendAsync(provider, query)).Single().Id);
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        var childId = await SendAsync(provider, NewCategory(storeId, "Keyboards", "keyboards"));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.HasCount(2, await SendAsync(provider, query));
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        await SendAsync(provider, new ChangeCategoryParentCommand(storeId, childId, parentId));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.AreEqual(childId, (await SendAsync(provider, query)).Single().Children.Single().Id);
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        await SendAsync(provider, new UpdateCategoryCommand(storeId, childId, "Mechanical keyboards", "mechanical", null, null, 0));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.AreEqual("Mechanical keyboards", (await SendAsync(provider, query)).Single().Children.Single().Name);
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        await SendAsync(provider, new DeactivateCategoryCommand(storeId, childId));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.IsFalse((await SendAsync(provider, query)).Single().Children.Single().IsActive);
        await WaitUntilAsync(() => redis.KeyExistsAsync(key));
        await SendAsync(provider, new ActivateCategoryCommand(storeId, childId));

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.IsTrue((await SendAsync(provider, query)).Single().Children.Single().IsActive);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var payloads = await db.OutboxMessages.Where(x => x.StoreId == storeId).Select(x => x.Payload).ToListAsync();
        var changes = payloads.Select(x => JsonSerializer.Deserialize<CategoryChangedIntegrationEvent>(
            x, JsonSerializerOptions.Web)!).ToArray();
        Assert.HasCount(6, changes);
        CollectionAssert.AreEquivalent(Enum.GetValues<CategoryChangeKind>(),
            changes.Where(x => x.CategoryId == childId).Select(x => x.Kind).ToArray());
    }

    private static void AddCategoryTestServices(IServiceCollection services)
    {
        services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssemblyContaining<GetCategoryTreeQueryHandler>());
        var subscriptions = new Mock<ISubscriptionModuleApi>(MockBehavior.Strict);
        subscriptions.Setup(x => x.GetQuotaAsync(
                It.Is<QuotaRequest>(request => request.QuotaKey == SubscriptionQuotaKeys.CatalogCategories),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((QuotaRequest request, CancellationToken _) => new QuotaResult(request.TenantId, request.QuotaKey, 10));
        services.AddSingleton(subscriptions.Object);
    }

    private static CreateCategoryCommand NewCategory(Guid storeId, string name, string slug)
    {
        return new CreateCategoryCommand(storeId, name, slug, null, null, null, 0);
    }

    private static async Task<T> SendAsync<T>(ServiceProvider provider, IRequest<T> request)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private static async Task SendAsync(ServiceProvider provider, IRequest request)
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }
}
