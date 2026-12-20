using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Messaging.Abstractions.Publishing;
using Store.Application.Stores.Caching;
using Store.Contracts.IntegrationEvents;

namespace Store.Infrastructure.Messaging;

public sealed class StoreCacheInvalidationReceiver(
    StoreCacheKeys stores,
    IDistributedCacheInvalidator invalidator)
    : IIntegrationMessageReceiver<StoreCacheInvalidationConsumerIdentity>
{
    public async Task ReceiveAsync(IntegrationMessage message, CancellationToken cancellationToken = default)
    {
        var change = message.ReadEvent<StoreChangedIntegrationEvent>();
        if (change.StoreId == Guid.Empty || change.TenantId == Guid.Empty || !Enum.IsDefined(change.Kind))
            throw new InvalidDataException("Invalid store change.");

        await invalidator.InvalidateAsync(stores.AdminStoreInfo(change.TenantId), cancellationToken);
    }
}
