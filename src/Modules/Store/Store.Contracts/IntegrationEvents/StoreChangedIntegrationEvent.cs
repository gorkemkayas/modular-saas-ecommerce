using BuildingBlocks.Messaging.Abstractions.Events;

namespace Store.Contracts.IntegrationEvents;

public enum StoreChangeKind
{
    ProfileUpdated = 1,
    SlugChanged = 2,
    Published = 3,
    Unpublished = 4,
    Activated = 5,
    Suspended = 6,
    Archived = 7,
    PendingStoreDeleted = 8
}

public sealed record StoreChangedIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    Guid StoreId,
    Guid TenantId,
    StoreChangeKind Kind) : IIntegrationEvent
{
    public const string EventType = "store.store-changed.v1";
    string IIntegrationEvent.EventType => EventType;
}
