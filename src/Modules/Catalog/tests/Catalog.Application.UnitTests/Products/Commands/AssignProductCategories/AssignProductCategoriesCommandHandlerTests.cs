using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.Commands.AssignProductCategories;
using Catalog.Domain.Entities;
using Catalog.Domain.Repositories;
using Catalog.Domain.ValueObjects;
using Moq;

namespace Catalog.Application.UnitTests.Products.Commands.AssignProductCategories;

[TestClass]
public sealed class AssignProductCategoriesCommandHandlerTests
{
    private readonly Product _product = Product.CreateSimple(
        Guid.NewGuid(), "Keyboard", Slug.Create("keyboard"), Sku.Create("KEY-001"));
    private readonly Guid _categoryId = Guid.NewGuid();
    private readonly Mock<IUnitOfWork> _unitOfWork = new(MockBehavior.Strict);
    private readonly Mock<ICacheService> _cacheService = new(MockBehavior.Strict);

    [TestMethod]
    public async Task Handle_RemovesProductDetailKeyAfterSaveCompletes()
    {
        var command = new AssignProductCategoriesCommand(_product.StoreId, _product.Id, [_categoryId]);
        var expectedKey = $"ecommerce:test:catalog:v1:tenant:{command.StoreId:D}:product-detail:{command.ProductId:D}";
        var save = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _unitOfWork.Setup(x => x.SaveChangesAsync(CancellationToken.None)).Returns(save.Task);
        _cacheService.Setup(x => x.RemoveAsync(expectedKey, CancellationToken.None)).Returns(ValueTask.CompletedTask);

        var update = CreateHandler(categoryExists: true).Handle(command, CancellationToken.None);

        _unitOfWork.Verify(x => x.SaveChangesAsync(CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
        save.SetResult(1);
        await update;

        Assert.AreEqual(_categoryId, _product.Categories.Single().CategoryId);
        _cacheService.Verify(x => x.RemoveAsync(expectedKey, CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Handle_WhenCategoryDoesNotExistInStore_DoesNotSaveOrRemoveCacheEntry()
    {
        var command = new AssignProductCategoriesCommand(_product.StoreId, _product.Id, [_categoryId]);

        await Assert.ThrowsExactlyAsync<CategoryNotFoundException>(
            () => CreateHandler(categoryExists: false).Handle(command, CancellationToken.None));

        _unitOfWork.VerifyNoOtherCalls();
        _cacheService.VerifyNoOtherCalls();
    }

    private AssignProductCategoriesCommandHandler CreateHandler(bool categoryExists)
    {
        var products = new Mock<IProductRepository>(MockBehavior.Strict);
        products.Setup(x => x.GetByIdAsync(_product.StoreId, _product.Id, CancellationToken.None))
            .ReturnsAsync(_product);
        var categories = new Mock<ICategoryRepository>(MockBehavior.Strict);
        categories.Setup(x => x.ExistsByIdAsync(_product.StoreId, _categoryId, CancellationToken.None))
            .ReturnsAsync(categoryExists);

        return new AssignProductCategoriesCommandHandler(
            products.Object,
            categories.Object,
            _unitOfWork.Object,
            _cacheService.Object,
            new ProductCacheKeys(new CacheKey("test")));
    }
}
