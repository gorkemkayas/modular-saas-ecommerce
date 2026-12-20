using BuildingBlocks.Domain.Events;

namespace Catalog.Domain.Events;

public enum ProductChange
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

public sealed record ProductChangedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, Guid StoreId, Guid ProductId, ProductChange Kind) : IDomainEvent;
