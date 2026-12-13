using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Abstractions.Integrations;
using Catalog.Application.Abstractions.Queries;
using Catalog.Application.Caching;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Contracts;
using Catalog.Application.Products.Caching;
using Catalog.Contracts;
using Catalog.Domain.Repositories;
using Catalog.Infrastructure.Integrations.Pricing;
using Catalog.Infrastructure.Options;
using Catalog.Infrastructure.Persistence;
using Catalog.Infrastructure.Persistence.Repositories;
using Catalog.Infrastructure.ReadServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Catalog.Infrastructure.DependencyInjection
{
    public static class CatalogInfrastructureServiceCollectionExtensions
    {
        public static IServiceCollection AddCatalogInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.Configure<CatalogDatabaseOptions>(
                configuration.GetSection(CatalogDatabaseOptions.SectionName));

            services.AddDbContext<CatalogDbContext>((sp, options) =>
            {
                var dbOptions = sp.GetRequiredService<IOptions<CatalogDatabaseOptions>>().Value;

                if (string.IsNullOrWhiteSpace(dbOptions.ConnectionString))
                    throw new InvalidOperationException("Catalog module connection string is missing.");

                options.UseNpgsql(dbOptions.ConnectionString);
            });

            services.AddSingleton<ProductCacheKeys>();
            services.AddSingleton<CategoryCacheKeys>();

            services.AddOptions<ProductDetailCacheOptions>()
                .Bind(configuration.GetSection(ProductDetailCacheOptions.SectionName))
                .Validate(
                    options => options.LocalExpiration > TimeSpan.Zero &&
                               options.DistributedExpiration > TimeSpan.Zero,
                    $"{ProductDetailCacheOptions.SectionName} requires positive LocalExpiration and DistributedExpiration values.")
                .Validate(
                    options => options.LocalExpiration <= options.DistributedExpiration,
                    $"{ProductDetailCacheOptions.SectionName}:LocalExpiration must not exceed DistributedExpiration.")
                .ValidateOnStart();

            services.AddOptions<CategoryTreeCacheOptions>()
                .Bind(configuration.GetSection(CategoryTreeCacheOptions.SectionName))
                .Validate(
                    options => options.LocalExpiration > TimeSpan.Zero &&
                               options.DistributedExpiration > TimeSpan.Zero,
                    $"{CategoryTreeCacheOptions.SectionName} requires positive expiration values.")
                .Validate(
                    options => options.LocalExpiration <= options.DistributedExpiration,
                    $"{CategoryTreeCacheOptions.SectionName}:LocalExpiration must not exceed DistributedExpiration.")
                .ValidateOnStart();

            services.AddSingleton(sp =>
            {
                var productDetail = sp.GetRequiredService<IOptions<ProductDetailCacheOptions>>().Value;
                var categoryTree = sp.GetRequiredService<IOptions<CategoryTreeCacheOptions>>().Value;

                return new CatalogCachePolicies(
                    ProductDetail: new CachePolicy(productDetail.LocalExpiration, productDetail.DistributedExpiration),
                    CategoryTree: new CachePolicy(categoryTree.LocalExpiration, categoryTree.DistributedExpiration));
            });

            services.AddScoped<IProductRepository, ProductRepository>();
            services.AddScoped<ICategoryRepository, CategoryRepository>();
            services.AddScoped<IBrandRepository, BrandRepository>();
            services.AddScoped<IAttributeDefinitionRepository, AttributeDefinitionRepository>();

            services.AddScoped<IProductReadService, ProductReadService>();
            services.AddScoped<ICategoryReadService, CategoryReadService>();
            services.AddScoped<IBrandReadService, BrandReadService>();
            services.AddScoped<IAttributeDefinitionReadService, AttributeDefinitionReadService>();
            services.AddScoped<IStorefrontCatalogReadService, StorefrontCatalogReadService>();

            services.AddScoped<ICatalogModuleApi, CatalogModuleApi>();
            services.AddScoped<IProductPricingAvailabilityChecker, ProductPricingAvailabilityChecker>();
            services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<CatalogDbContext>());

            return services;
        }
    }
}
