using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Messaging.Abstractions.Publishing;
using BuildingBlocks.Messaging.RabbitMQ.Consuming;
using BuildingBlocks.Messaging.RabbitMQ.DependencyInjection;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Infrastructure.DependencyInjection;
using Catalog.Infrastructure.Messaging;
using Catalog.Infrastructure.Persistence;
using ECommerce.API.ExceptionHandlers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.API.Extensions
{
    public static class CatalogModuleRegistration
    {
        public static IServiceCollection AddCatalogModule(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddScoped<IIntegrationMessageReceiver<CatalogCacheInvalidationConsumerIdentity>,
                CatalogCacheInvalidationReceiver>();
            services.AddRabbitMqConsumer<CatalogCacheInvalidationConsumerIdentity>(
                configuration, "Modules:Catalog:CacheInvalidationConsumer",
                ProductChangedIntegrationEvent.EventType,
                CategoryChangedIntegrationEvent.EventType);
            services.AddOptions<RabbitMqConsumerOptions<CatalogCacheInvalidationConsumerIdentity>>()
                .Validate(options => !options.Enabled || configuration.GetValue<bool>("Caching:Redis:Enabled"),
                    "Catalog cache invalidation requires Redis.");

            if (configuration.GetValue<bool>("Modules:Catalog:Outbox:Enabled"))
                services.AddModuleOutbox<CatalogDbContext, CatalogOutboxPublisherIdentity>(
                    configuration, "Modules:Catalog:Outbox");

            services.AddExceptionHandler<CatalogExceptionHandler>();
            return services.AddCatalogInfrastructure(configuration);
        }
    }
}
