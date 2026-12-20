using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Messaging.Abstractions.Events;
using BuildingBlocks.Messaging.Abstractions.Publishing;
using BuildingBlocks.Messaging.RabbitMQ.Consuming;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Products.Caching;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Infrastructure.Messaging;
using ECommerce.API.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Store.Application.Stores.Caching;
using Store.Contracts.IntegrationEvents;
using Store.Infrastructure.Messaging;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class CacheInvalidationConsumerTests
{
    private readonly Mock<IDistributedCacheInvalidator> _invalidator = new(MockBehavior.Strict);

    [TestMethod]
    public async Task Registrations_UseIndependentQueuesAndBindings()
    {
        await using var provider = BuildProvider();
        var catalog = provider.GetRequiredService<IOptions<RabbitMqConsumerOptions<CatalogCacheInvalidationConsumerIdentity>>>().Value;
        var store = provider.GetRequiredService<IOptions<RabbitMqConsumerOptions<StoreCacheInvalidationConsumerIdentity>>>().Value;
        Assert.IsFalse(catalog.Enabled);
        Assert.IsFalse(store.Enabled);
        Assert.AreEqual("ecommerce.catalog.cache-invalidation", catalog.QueueName);
        Assert.AreEqual("ecommerce.store.cache-invalidation", store.QueueName);
        CollectionAssert.AreEquivalent(new[] { "catalog.product-changed.v1", "catalog.category-changed.v1" }, catalog.RoutingKeys);
        CollectionAssert.AreEqual(new[] { "store.store-changed.v1" }, store.RoutingKeys);
    }

    [TestMethod]
    public async Task Registration_RejectsEnabledConsumerWithoutRedis()
    {
        await using var provider = BuildProvider(true);
        Assert.ThrowsExactly<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<RabbitMqConsumerOptions<CatalogCacheInvalidationConsumerIdentity>>>().Value);
    }

    [TestMethod]
    public async Task Catalog_MapsAllChangesAndRepeatsInvalidationOnRedelivery()
    {
        await using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var receiver = scope.ServiceProvider.GetRequiredService<IIntegrationMessageReceiver<CatalogCacheInvalidationConsumerIdentity>>();
        var store = Guid.NewGuid();
        var product = Guid.NewGuid();
        var detail = provider.GetRequiredService<ProductCacheKeys>().Detail(store, product);
        var tree = provider.GetRequiredService<CategoryCacheKeys>().Tree(store);
        _invalidator.Setup(x => x.InvalidateAsync(detail, default)).Returns(ValueTask.CompletedTask);
        _invalidator.Setup(x => x.InvalidateAsync(tree, default)).Returns(ValueTask.CompletedTask);
        foreach (var kind in Enum.GetValues<ProductChangeKind>())
        {
            var message = Envelope(new ProductChangedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, store, product, kind));
            await receiver.ReceiveAsync(message);
            await receiver.ReceiveAsync(message);
        }
        foreach (var kind in Enum.GetValues<CategoryChangeKind>())
            await receiver.ReceiveAsync(Envelope(new CategoryChangedIntegrationEvent(
                Guid.NewGuid(), DateTime.UtcNow, store, Guid.NewGuid(), kind)));

        _invalidator.Verify(x => x.InvalidateAsync(detail, default), Times.Exactly(20));
        _invalidator.Verify(x => x.InvalidateAsync(tree, default), Times.Exactly(5));
    }

    [TestMethod]
    public async Task Store_UsesTenantEvenForDeletedStoreAndPropagatesFailure()
    {
        await using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var receiver = scope.ServiceProvider.GetRequiredService<IIntegrationMessageReceiver<StoreCacheInvalidationConsumerIdentity>>();
        var tenant = Guid.NewGuid();
        var key = provider.GetRequiredService<StoreCacheKeys>().AdminStoreInfo(tenant);
        var change = new StoreChangedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), tenant,
            StoreChangeKind.PendingStoreDeleted);
        _invalidator.Setup(x => x.InvalidateAsync(key, default)).Throws(new TimeoutException());
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => receiver.ReceiveAsync(Envelope(change)));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            receiver.ReceiveAsync(Envelope(change with { TenantId = Guid.Empty })));
        _invalidator.Verify(x => x.InvalidateAsync(key, default), Times.Once);
    }

    [TestMethod]
    public async Task Catalog_RejectsInvalidMessagesBeforeRemoval()
    {
        await using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var receiver = scope.ServiceProvider.GetRequiredService<IIntegrationMessageReceiver<CatalogCacheInvalidationConsumerIdentity>>();
        var change = new ProductChangedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), Guid.NewGuid(),
            ProductChangeKind.Archived);
        var valid = Envelope(change);
        IntegrationMessage[] invalid =
        [
            valid with { Id = Guid.NewGuid() },
            valid with { RoutingKey = "unexpected" },
            valid with { EventType = "unexpected" },
            valid with { Payload = "null" },
            valid with { Payload = "{" },
            valid with { OccurredOnUtc = valid.OccurredOnUtc.AddSeconds(1) },
            Envelope(change with { Kind = 0 }),
            Envelope(change with { ProductId = Guid.Empty }),
            Envelope(change with { StoreId = Guid.Empty })
        ];
        foreach (var message in invalid)
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => receiver.ReceiveAsync(message));
        _invalidator.VerifyNoOtherCalls();
    }

    private static IntegrationMessage Envelope(IIntegrationEvent change) =>
        new(change.Id, change.EventType, change.EventType,
            JsonSerializer.Serialize(change, change.GetType(), JsonSerializerOptions.Web),
            DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(change.OccurredOnUtc).ToUnixTimeSeconds()).UtcDateTime);

    private ServiceProvider BuildProvider(bool enableCatalog = false)
    {
        var config = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json").Build();
        if (enableCatalog)
        {
            config["Modules:Catalog:CacheInvalidationConsumer:Enabled"] = "true";
            config["Caching:Redis:Enabled"] = "false";
        }

        var services = new ServiceCollection();
        services.AddSingleton(new CacheKey("test"));
        services.AddSingleton(_invalidator.Object);
        services.AddCatalogModule(config);
        services.AddStoreModule(config);
        return services.BuildServiceProvider(validateScopes: true);
    }
}
