using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.Commands.UpdateProductDetails;
using Catalog.Domain.Entities;
using Catalog.Domain.Repositories;
using Catalog.Domain.ValueObjects;
using Moq;

namespace Catalog.Application.UnitTests.Products.Commands.UpdateProductDetails;

[TestClass]
public sealed class UpdateProductDetailsCommandHandlerTests
{
    private readonly Product _product = Product.CreateSimple(
        Guid.NewGuid(), "Keyboard", Slug.Create("keyboard"), Sku.Create("KEY-001"));
    private readonly Mock<IUnitOfWork> _unitOfWork = new(MockBehavior.Strict);
    private readonly Mock<ICacheService> _cacheService = new(MockBehavior.Strict);

    [TestMethod]
    public async Task Handle_RemovesProductDetailKeyOnlyAfterSaveCompletes()
    {
        var command = CreateCommand();
        var expectedKey = $"ecommerce:test:catalog:v1:tenant:{command.StoreId:D}:product-detail:{command.ProductId:D}";
        var save = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _unitOfWork.Setup(x => x.SaveChangesAsync(CancellationToken.None)).Returns(save.Task);
        _cacheService.Setup(x => x.RemoveAsync(expectedKey, CancellationToken.None))
            .Returns(ValueTask.CompletedTask);

        var update = CreateHandler().Handle(command, CancellationToken.None);

        _unitOfWork.Verify(x => x.SaveChangesAsync(CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
        save.SetResult(1);
        await update;

        _cacheService.Verify(x => x.RemoveAsync(expectedKey, CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Handle_WhenSaveFails_DoesNotRemoveCacheEntry()
    {
        var command = CreateCommand();
        var saveFailure = new InvalidOperationException("Database write failed.");
        _unitOfWork.Setup(x => x.SaveChangesAsync(CancellationToken.None)).ThrowsAsync(saveFailure);

        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => CreateHandler().Handle(command, CancellationToken.None));

        Assert.AreSame(saveFailure, actual);
        _unitOfWork.Verify(x => x.SaveChangesAsync(CancellationToken.None), Times.Once);
        _cacheService.VerifyNoOtherCalls();
    }

    private UpdateProductDetailsCommand CreateCommand()
    {
        return new UpdateProductDetailsCommand(_product.StoreId, _product.Id, "Updated keyboard", null, null, null);
    }

    private UpdateProductDetailsCommandHandler CreateHandler()
    {
        var products = new Mock<IProductRepository>(MockBehavior.Strict);
        products.Setup(x => x.GetByIdAsync(_product.StoreId, _product.Id, CancellationToken.None))
            .ReturnsAsync(_product);

        return new UpdateProductDetailsCommandHandler(
            products.Object,
            Mock.Of<IBrandRepository>(),
            _unitOfWork.Object,
            _cacheService.Object,
            new ProductCacheKeys(new CacheKey("test")));
    }
}
