using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Catalog.Application.Abstractions.Queries;
using Catalog.Application.Caching;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.DTOs;
using Catalog.Application.Products.Queries.GetProductById;
using Catalog.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class ProductDetailCacheTests
{
    [TestMethod]
    public async Task Handle_ReusesCachedProductWithinItsStore()
    {
        await using var provider = BuildCacheProvider();
        var readService = new Mock<IProductReadService>(MockBehavior.Strict);
        var query = new GetProductByIdQuery(Guid.NewGuid(), Guid.NewGuid());
        var otherStore = Guid.NewGuid();
        var product = new ProductDto(
            query.ProductId, query.StoreId, "Test product", null, null, "test-product", null, null,
            ProductType.Simple, ProductStatus.Active, false, null, DateTime.UnixEpoch, DateTime.UnixEpoch,
            [new ProductCategoryAssignmentDto(Guid.NewGuid(), true, 0)], [], [], []);

        readService.Setup(service => service.GetByIdAsync(query.StoreId, query.ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        readService.Setup(service => service.GetByIdAsync(otherStore, query.ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductDto?)null);
        var handler = CreateHandler(provider, readService.Object);

        var firstRead = await handler.Handle(query, CancellationToken.None);
        var cachedRead = await handler.Handle(query, CancellationToken.None);

        Assert.AreEqual(JsonSerializer.Serialize(product), JsonSerializer.Serialize(firstRead));
        Assert.AreEqual(JsonSerializer.Serialize(product), JsonSerializer.Serialize(cachedRead));
        Assert.IsNull(await handler.Handle(new GetProductByIdQuery(otherStore, query.ProductId), CancellationToken.None));

        readService.Verify(service => service.GetByIdAsync(query.StoreId, query.ProductId, It.IsAny<CancellationToken>()), Times.Once);
        readService.Verify(service => service.GetByIdAsync(otherStore, query.ProductId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_DoesNotCacheMissingProduct()
    {
        await using var provider = BuildCacheProvider();
        var readService = new Mock<IProductReadService>(MockBehavior.Strict);
        var query = new GetProductByIdQuery(Guid.NewGuid(), Guid.NewGuid());
        readService.Setup(service => service.GetByIdAsync(query.StoreId, query.ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductDto?)null);
        var handler = CreateHandler(provider, readService.Object);

        Assert.IsNull(await handler.Handle(query, CancellationToken.None));
        Assert.IsNull(await handler.Handle(query, CancellationToken.None));

        readService.Verify(service => service.GetByIdAsync(query.StoreId, query.ProductId, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static ServiceProvider BuildCacheProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(new ConfigurationBuilder().Build());
        return services.BuildServiceProvider();
    }

    private static GetProductByIdQueryHandler CreateHandler(IServiceProvider provider, IProductReadService readService)
    {
        return new GetProductByIdQueryHandler(
            readService,
            provider.GetRequiredService<ICacheService>(),
            new ProductCacheKeys(new CacheKey("test")),
            new CatalogCachePolicies(
                ProductDetail: new CachePolicy(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5)),
                CategoryTree: new CachePolicy(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(15))));
    }
}
