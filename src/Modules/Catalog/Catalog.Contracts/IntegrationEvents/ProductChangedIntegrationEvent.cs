using BuildingBlocks.Messaging.Abstractions.Events;

namespace Catalog.Contracts.IntegrationEvents;

public enum ProductChangeKind
{
    DetailsUpdated = 1,
    SlugChanged = 2,
    CategoriesAssigned = 3,
    AttributesChanged = 4,
    VariantAdded = 5,
    MediaAdded = 6,
    Activated = 7,
    Archived = 8,
    Published = 9,
    Unpublished = 10
}

public sealed record ProductChangedIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    Guid StoreId,
    Guid ProductId,
    ProductChangeKind Kind) : IIntegrationEvent
{
    public const string EventType = "catalog.product-changed.v1";
    string IIntegrationEvent.EventType => EventType;
}
