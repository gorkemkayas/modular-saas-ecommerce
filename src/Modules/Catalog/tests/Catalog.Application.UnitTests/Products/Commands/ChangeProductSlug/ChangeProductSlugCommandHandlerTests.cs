using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.Commands.ChangeProductSlug;
using Catalog.Domain.Entities;
using Catalog.Domain.Repositories;
using Catalog.Domain.ValueObjects;
using Moq;

namespace Catalog.Application.UnitTests.Products.Commands.ChangeProductSlug;

[TestClass]
public sealed class ChangeProductSlugCommandHandlerTests
{
    private const string NewSlug = "wireless-keyboard";
    private readonly Product _product = Product.CreateSimple(
        Guid.NewGuid(), "Keyboard", Slug.Create("keyboard"), Sku.Create("KEY-001"));
    private readonly Mock<IUnitOfWork> _unitOfWork = new(MockBehavior.Strict);
    private readonly Mock<ICacheService> _cacheService = new(MockBehavior.Strict);

    [TestMethod]
    public async Task Handle_RemovesProductDetailKeyAfterSaveCompletes()
    {
        var command = new ChangeProductSlugCommand(_product.StoreId, _product.Id, NewSlug);
        var expectedKey = $"ecommerce:test:catalog:v1:tenant:{command.StoreId:D}:product-detail:{command.ProductId:D}";
        var save = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _unitOfWork.Setup(x => x.SaveChangesAsync(CancellationToken.None)).Returns(save.Task);
        _cacheService.Setup(x => x.RemoveAsync(expectedKey, CancellationToken.None)).Returns(ValueTask.CompletedTask);

        var update = CreateHandler(slugExists: false).Handle(command, CancellationToken.None);

        _unitOfWork.Verify(x => x.SaveChangesAsync(CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
        save.SetResult(1);
        await update;

        Assert.AreEqual(NewSlug, _product.Slug.Value);
        _cacheService.Verify(x => x.RemoveAsync(expectedKey, CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Handle_WhenSlugAlreadyExists_DoesNotSaveOrRemoveCacheEntry()
    {
        var command = new ChangeProductSlugCommand(_product.StoreId, _product.Id, NewSlug);

        await Assert.ThrowsExactlyAsync<DuplicateProductSlugException>(
            () => CreateHandler(slugExists: true).Handle(command, CancellationToken.None));

        Assert.AreEqual("keyboard", _product.Slug.Value);
        _unitOfWork.VerifyNoOtherCalls();
        _cacheService.VerifyNoOtherCalls();
    }

    private ChangeProductSlugCommandHandler CreateHandler(bool slugExists)
    {
        var products = new Mock<IProductRepository>(MockBehavior.Strict);
        products.Setup(x => x.GetByIdAsync(_product.StoreId, _product.Id, CancellationToken.None))
            .ReturnsAsync(_product);
        products.Setup(x => x.ExistsBySlugAsync(
                _product.StoreId, It.Is<Slug>(slug => slug.Value == NewSlug), _product.Id, CancellationToken.None))
            .ReturnsAsync(slugExists);

        return new ChangeProductSlugCommandHandler(
            products.Object,
            _unitOfWork.Object,
            _cacheService.Object,
            new ProductCacheKeys(new CacheKey("test")));
    }
}
