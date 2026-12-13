using BuildingBlocks.Application.Abstractions.Caching;
using ECommerce.API.ExceptionHandlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Store.Application.Abstractions;
using Store.Application.Caching;
using Store.Application.Stores.Caching;
using Store.Contracts;
using Store.Domain.Stores;
using Store.Infrastructure.Integrations;
using Store.Infrastructure.Options;
using Store.Infrastructure.Persistance;
using Store.Infrastructure.Persistance.Repositories;

namespace ECommerce.API.Extensions
{
    public static class StoreModuleRegistration
    {
        public static IServiceCollection AddStoreModule(
       this IServiceCollection services,
       IConfiguration configuration)
        {
            services.AddExceptionHandler<StoreExceptionHandler>();
            services.Configure<StoreDatabaseOptions>(
                configuration.GetSection(StoreDatabaseOptions.SectionName));

            services.AddSingleton<StoreCacheKeys>();

            services.AddOptions<AdminStoreInfoCacheOptions>()
                .Bind(configuration.GetSection(AdminStoreInfoCacheOptions.SectionName))
                .Validate(
                    options => options.LocalExpiration > TimeSpan.Zero &&
                               options.DistributedExpiration > TimeSpan.Zero,
                    $"{AdminStoreInfoCacheOptions.SectionName} requires positive expiration values.")
                .Validate(
                    options => options.LocalExpiration <= options.DistributedExpiration,
                    $"{AdminStoreInfoCacheOptions.SectionName}:LocalExpiration must not exceed DistributedExpiration.")
                .ValidateOnStart();

            services.AddSingleton(sp =>
            {
                var options = sp.GetRequiredService<IOptions<AdminStoreInfoCacheOptions>>().Value;

                return new StoreCachePolicies(
                    AdminStoreInfo: new CachePolicy(
                        options.LocalExpiration,
                        options.DistributedExpiration));
            });

            services.AddDbContext<StoreDbContext>((sp, options) =>
            {
                var dbOptions = sp.GetRequiredService<IOptions<StoreDatabaseOptions>>().Value;

                if (string.IsNullOrWhiteSpace(dbOptions.ConnectionString))
                    throw new InvalidOperationException("Store module connection string is missing.");

                options.UseNpgsql(dbOptions.ConnectionString);
            });

            services.AddScoped<IStoreRepository, StoreRepository>();
            services.AddScoped<IStoreModuleApi, StoreModuleApi>();
            services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<StoreDbContext>());

            return services;
        }
    }
}
