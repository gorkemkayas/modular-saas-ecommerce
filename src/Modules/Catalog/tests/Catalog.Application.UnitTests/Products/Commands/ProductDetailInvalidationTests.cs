using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Abstractions.Integrations;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.Commands.ActivateProduct;
using Catalog.Application.Products.Commands.AddProductMedia;
using Catalog.Application.Products.Commands.AddVariant;
using Catalog.Application.Products.Commands.ArchiveProduct;
using Catalog.Application.Products.Commands.PublishProduct;
using Catalog.Application.Products.Commands.SetProductAttributes;
using Catalog.Application.Products.Commands.UnpublishProduct;
using Catalog.Domain.Entities;
using Catalog.Domain.Enums;
using Catalog.Domain.Repositories;
using Catalog.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Subscription.Contracts;

namespace Catalog.Application.UnitTests.Products.Commands;

[TestClass]
public sealed class ProductDetailInvalidationTests
{
    private readonly Guid _storeId = Guid.NewGuid();
    private readonly Mock<IProductRepository> _products = new(MockBehavior.Strict);
    private readonly Mock<IUnitOfWork> _unitOfWork = new(MockBehavior.Strict);
    private readonly Mock<ICacheService> _cache = new(MockBehavior.Strict);
    private readonly ProductCacheKeys _keys = new(new CacheKey("test"));

    [TestMethod]
    public Task SetProductAttributes_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        var definition = CreateAttributeDefinition(isVariantDefining: false);
        var handler = new SetProductAttributesCommandHandler(
            _products.Object, SetUpAttributeRepository(definition), _unitOfWork.Object, _cache.Object, _keys);
        var command = new SetProductAttributesCommand(_storeId, product.Id, [new(definition.Id, "Red")]);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task AddVariant_InvalidatesAfterSave()
    {
        var product = Product.CreateVariant(_storeId, "Keyboard", Slug.Create("keyboard"));
        var definition = CreateAttributeDefinition(isVariantDefining: true);
        _products.Setup(x => x.ExistsBySkuAsync(_storeId, It.IsAny<Sku>(), null, null, CancellationToken.None))
            .ReturnsAsync(false);
        var handler = new AddVariantCommandHandler(
            _products.Object, SetUpAttributeRepository(definition), _unitOfWork.Object,
            NullLogger<AddVariantCommandHandler>.Instance, _cache.Object, _keys);
        var command = new AddVariantCommand(_storeId, product.Id, "KEY-RED", "Red", 0, [new(definition.Id, "Red")]);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task AddProductMedia_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        var subscriptions = new Mock<ISubscriptionModuleApi>(MockBehavior.Strict);
        var quotaRequest = new QuotaRequest(_storeId, SubscriptionQuotaKeys.CatalogMediaPerProduct);
        subscriptions.Setup(x => x.GetQuotaAsync(quotaRequest, CancellationToken.None))
            .ReturnsAsync(new QuotaResult(_storeId, SubscriptionQuotaKeys.CatalogMediaPerProduct, 5));
        var handler = new AddProductMediaCommandHandler(
            _products.Object, subscriptions.Object, _unitOfWork.Object, _cache.Object, _keys);
        var command = new AddProductMediaCommand(
            _storeId, product.Id, MediaType.Image, "https://example.test/keyboard.jpg", null, true, 0, null);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task ActivateProduct_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        var handler = new ActivateProductCommandHandler(_products.Object, _unitOfWork.Object, _cache.Object, _keys);
        var command = new ActivateProductCommand(_storeId, product.Id);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task ArchiveProduct_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        var handler = new ArchiveProductCommandHandler(_products.Object, _unitOfWork.Object, _cache.Object, _keys);
        var command = new ArchiveProductCommand(_storeId, product.Id);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task PublishProduct_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        var pricing = new Mock<IProductPricingAvailabilityChecker>();
        pricing.Setup(x => x.HasRequiredPricesAsync(
                _storeId, It.IsAny<IReadOnlyCollection<ProductPricingAvailabilityTarget>>(), CancellationToken.None))
            .ReturnsAsync(true);
        var handler = new PublishProductCommandHandler(
            _products.Object, pricing.Object, _unitOfWork.Object, _cache.Object, _keys);
        var command = new PublishProductCommand(_storeId, product.Id);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    [TestMethod]
    public Task UnpublishProduct_InvalidatesAfterSave()
    {
        var product = CreateSimpleProduct();
        product.Publish();
        var handler = new UnpublishProductCommandHandler(_products.Object, _unitOfWork.Object, _cache.Object, _keys);
        var command = new UnpublishProductCommand(_storeId, product.Id);

        return VerifyInvalidationAsync(product, () => handler.Handle(command, CancellationToken.None));
    }

    private async Task VerifyInvalidationAsync(Product product, Func<Task> handle)
    {
        var expectedKey = $"ecommerce:test:catalog:v1:tenant:{_storeId:D}:product-detail:{product.Id:D}";
        var save = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _products.Setup(x => x.GetByIdAsync(_storeId, product.Id, CancellationToken.None)).ReturnsAsync(product);
        _unitOfWork.Setup(x => x.SaveChangesAsync(CancellationToken.None)).Returns(save.Task);
        _cache.Setup(x => x.RemoveAsync(expectedKey, CancellationToken.None)).Returns(ValueTask.CompletedTask);

        var update = handle();
        if (update.IsFaulted)
            await update;

        _unitOfWork.Verify(x => x.SaveChangesAsync(CancellationToken.None), Times.Once);
        _cache.VerifyNoOtherCalls();
        save.SetResult(1);
        await update.WaitAsync(TimeSpan.FromSeconds(5));

        _cache.Verify(x => x.RemoveAsync(expectedKey, CancellationToken.None), Times.Once);
        _cache.VerifyNoOtherCalls();
    }

    private Product CreateSimpleProduct()
    {
        var product = Product.CreateSimple(_storeId, "Keyboard", Slug.Create("keyboard"), Sku.Create("KEY-001"));
        product.AssignCategories([Guid.NewGuid()]);
        return product;
    }

    private AttributeDefinition CreateAttributeDefinition(bool isVariantDefining)
    {
        return AttributeDefinition.Create(
            _storeId, "Color", AttributeCode.Create("color"), AttributeDataType.String,
            isVariantDefining: isVariantDefining);
    }

    private IAttributeDefinitionRepository SetUpAttributeRepository(AttributeDefinition definition)
    {
        var attributes = new Mock<IAttributeDefinitionRepository>(MockBehavior.Strict);
        attributes.Setup(x => x.GetByIdsAsync(
                _storeId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(definition.Id)),
                CancellationToken.None))
            .ReturnsAsync(new[] { definition });
        return attributes.Object;
    }
}
