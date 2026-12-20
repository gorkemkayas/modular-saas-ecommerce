using BuildingBlocks.Domain.Events;

namespace Catalog.Domain.Events;

public enum CategoryChange
{
    Created = 1,
    Updated = 2,
    ParentChanged = 3,
    Activated = 4,
    Deactivated = 5
}

public sealed record CategoryChangedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, Guid StoreId, Guid CategoryId, CategoryChange Kind) : IDomainEvent;
