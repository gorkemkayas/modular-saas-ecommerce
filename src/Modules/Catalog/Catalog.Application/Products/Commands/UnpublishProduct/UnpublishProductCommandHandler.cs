using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Domain.Repositories;
using MediatR;

namespace Catalog.Application.Products.Commands.UnpublishProduct
{
    public sealed class UnpublishProductCommandHandler : IRequestHandler<UnpublishProductCommand>
    {
        private readonly IProductRepository _productRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly ProductCacheKeys _productCacheKeys;

        public UnpublishProductCommandHandler(
            IProductRepository productRepository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            ProductCacheKeys productCacheKeys)
        {
            _productRepository = productRepository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _productCacheKeys = productCacheKeys;
        }

        public async Task Handle(UnpublishProductCommand command, CancellationToken cancellationToken)
        {
            var product = await _productRepository.GetByIdAsync(command.StoreId, command.ProductId, cancellationToken);
            if (product is null)
                throw new ProductNotFoundException(command.ProductId);

            product.Unpublish();

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _productCacheKeys.Detail(command.StoreId, command.ProductId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
