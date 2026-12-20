using BuildingBlocks.Domain.Events;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using Store.Contracts.IntegrationEvents;
using Store.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Store.Application.Abstractions;

namespace Store.Infrastructure.Persistance
{
    public sealed class StoreDbContext : DomainEventOutboxDbContext, IUnitOfWork
    {
        public StoreDbContext(DbContextOptions<StoreDbContext> options)
            : base(options)
        {
        }

        public DbSet<Store.Domain.Stores.Store> Stores => Set<Store.Domain.Stores.Store>();

        protected override Task StageEventAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            switch (domainEvent)
            {
                case StoreChangedDomainEvent change:
                    if (change.Kind == StoreChange.PendingStoreDeleted &&
                        !ChangeTracker.Entries<Store.Domain.Stores.Store>().Any(entry =>
                            entry.State == EntityState.Deleted && entry.Entity.Id == change.StoreId))
                        throw new InvalidOperationException("Pending store deletion must include the store removal.");

                    StageIntegrationEvent(change.StoreId, new StoreChangedIntegrationEvent(
                        change.Id, change.OccurredOnUtc, change.StoreId, change.TenantId, change.Kind switch
                        {
                            StoreChange.ProfileUpdated => StoreChangeKind.ProfileUpdated,
                            StoreChange.SlugChanged => StoreChangeKind.SlugChanged,
                            StoreChange.Published => StoreChangeKind.Published,
                            StoreChange.Unpublished => StoreChangeKind.Unpublished,
                            StoreChange.Activated => StoreChangeKind.Activated,
                            StoreChange.Suspended => StoreChangeKind.Suspended,
                            StoreChange.Archived => StoreChangeKind.Archived,
                            StoreChange.PendingStoreDeleted => StoreChangeKind.PendingStoreDeleted,
                            _ => throw new InvalidOperationException("Unsupported Store change.")
                        }));
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported Store event {domainEvent.GetType().Name}.");
            }

            return Task.CompletedTask;
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(StoreDbContext).Assembly);
            base.OnModelCreating(modelBuilder);
        }
    }
}
