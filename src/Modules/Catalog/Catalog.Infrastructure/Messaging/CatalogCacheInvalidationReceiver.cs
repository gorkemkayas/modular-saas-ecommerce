using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Messaging.Abstractions.Publishing;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Products.Caching;
using Catalog.Contracts.IntegrationEvents;

namespace Catalog.Infrastructure.Messaging;

public sealed class CatalogCacheInvalidationReceiver(
    ProductCacheKeys products,
    CategoryCacheKeys categories,
    IDistributedCacheInvalidator invalidator)
    : IIntegrationMessageReceiver<CatalogCacheInvalidationConsumerIdentity>
{
    public async Task ReceiveAsync(IntegrationMessage message, CancellationToken cancellationToken = default)
    {
        var key = message.EventType switch
        {
            ProductChangedIntegrationEvent.EventType => ProductKey(message.ReadEvent<ProductChangedIntegrationEvent>()),
            CategoryChangedIntegrationEvent.EventType => CategoryKey(message.ReadEvent<CategoryChangedIntegrationEvent>()),
            _ => throw new InvalidDataException("Unsupported Catalog cache event.")
        };

        await invalidator.InvalidateAsync(key, cancellationToken);
    }

    private string ProductKey(ProductChangedIntegrationEvent change)
    {
        if (change.StoreId == Guid.Empty || change.ProductId == Guid.Empty || !Enum.IsDefined(change.Kind))
            throw new InvalidDataException("Invalid product change.");

        return products.Detail(change.StoreId, change.ProductId);
    }

    private string CategoryKey(CategoryChangedIntegrationEvent change)
    {
        if (change.StoreId == Guid.Empty || change.CategoryId == Guid.Empty || !Enum.IsDefined(change.Kind))
            throw new InvalidDataException("Invalid category change.");

        return categories.Tree(change.StoreId);
    }
}
