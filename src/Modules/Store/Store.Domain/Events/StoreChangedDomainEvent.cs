using BuildingBlocks.Domain.Events;

namespace Store.Domain.Events;

public enum StoreChange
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

public sealed record StoreChangedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, Guid StoreId, Guid TenantId, StoreChange Kind) : IDomainEvent;
