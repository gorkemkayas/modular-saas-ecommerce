using BuildingBlocks.Domain.Events;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Domain.Events;
using Catalog.Application.Abstractions;
using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure.Persistence
{
    public sealed class CatalogDbContext : DomainEventOutboxDbContext, IUnitOfWork
    {
        public CatalogDbContext(DbContextOptions<CatalogDbContext> options)
            : base(options)
        {
        }

        public DbSet<Product> Products => Set<Product>();
        public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
        public DbSet<ProductMedia> ProductMediaItems => Set<ProductMedia>();
        public DbSet<ProductAttributeValue> ProductAttributeValues => Set<ProductAttributeValue>();
        public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
        public DbSet<Category> Categories => Set<Category>();
        public DbSet<Brand> Brands => Set<Brand>();
        public DbSet<AttributeDefinition> AttributeDefinitions => Set<AttributeDefinition>();

        protected override Task StageEventAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            switch (domainEvent)
            {
                case ProductChangedDomainEvent change:
                    StageIntegrationEvent(change.StoreId, new ProductChangedIntegrationEvent(
                        change.Id, change.OccurredOnUtc, change.StoreId, change.ProductId, change.Kind switch
                        {
                            ProductChange.DetailsUpdated => ProductChangeKind.DetailsUpdated,
                            ProductChange.SlugChanged => ProductChangeKind.SlugChanged,
                            ProductChange.CategoriesAssigned => ProductChangeKind.CategoriesAssigned,
                            ProductChange.AttributesChanged => ProductChangeKind.AttributesChanged,
                            ProductChange.VariantAdded => ProductChangeKind.VariantAdded,
                            ProductChange.MediaAdded => ProductChangeKind.MediaAdded,
                            ProductChange.Activated => ProductChangeKind.Activated,
                            ProductChange.Archived => ProductChangeKind.Archived,
                            ProductChange.Published => ProductChangeKind.Published,
                            ProductChange.Unpublished => ProductChangeKind.Unpublished,
                            _ => throw new InvalidOperationException("Unsupported Product change.")
                        }));
                    break;
                case CategoryChangedDomainEvent change:
                    StageIntegrationEvent(change.StoreId, new CategoryChangedIntegrationEvent(
                        change.Id, change.OccurredOnUtc, change.StoreId, change.CategoryId, change.Kind switch
                        {
                            CategoryChange.Created => CategoryChangeKind.Created,
                            CategoryChange.Updated => CategoryChangeKind.Updated,
                            CategoryChange.ParentChanged => CategoryChangeKind.ParentChanged,
                            CategoryChange.Activated => CategoryChangeKind.Activated,
                            CategoryChange.Deactivated => CategoryChangeKind.Deactivated,
                            _ => throw new InvalidOperationException("Unsupported Category change.")
                        }));
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported Catalog event {domainEvent.GetType().Name}.");
            }

            return Task.CompletedTask;
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);

            base.OnModelCreating(modelBuilder);
        }
    }
}
