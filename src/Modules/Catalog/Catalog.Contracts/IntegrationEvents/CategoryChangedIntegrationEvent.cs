using BuildingBlocks.Messaging.Abstractions.Events;

namespace Catalog.Contracts.IntegrationEvents;

public enum CategoryChangeKind
{
    Created = 1,
    Updated = 2,
    ParentChanged = 3,
    Activated = 4,
    Deactivated = 5
}

public sealed record CategoryChangedIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    Guid StoreId,
    Guid CategoryId,
    CategoryChangeKind Kind) : IIntegrationEvent
{
    public const string EventType = "catalog.category-changed.v1";
    string IIntegrationEvent.EventType => EventType;
}
