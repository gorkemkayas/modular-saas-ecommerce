using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Domain.Repositories;
using MediatR;

namespace Catalog.Application.Products.Commands.UpdateProductDetails
{
    public sealed class UpdateProductDetailsCommandHandler : IRequestHandler<UpdateProductDetailsCommand>
    {
        private readonly IProductRepository _productRepository;
        private readonly IBrandRepository _brandRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly ProductCacheKeys _productCacheKeys;
        public UpdateProductDetailsCommandHandler(
            IProductRepository productRepository,
            IBrandRepository brandRepository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            ProductCacheKeys productCacheKeys)
        {
            _productRepository = productRepository;
            _brandRepository = brandRepository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _productCacheKeys = productCacheKeys;
        }

        public async Task Handle(UpdateProductDetailsCommand command, CancellationToken cancellationToken)
        {
            var product = await _productRepository.GetByIdAsync(command.StoreId, command.ProductId, cancellationToken);
            if (product is null)
                throw new ProductNotFoundException(command.ProductId);

            if (command.BrandId.HasValue &&
                !await _brandRepository.ExistsByIdAsync(command.StoreId, command.BrandId.Value, cancellationToken))
            {
                throw new BrandNotFoundException(command.BrandId.Value);
            }

            product.UpdateDetails(command.Name, command.ShortDescription, command.Description);
            product.ChangeBrand(command.BrandId);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _productCacheKeys.Detail(command.StoreId, command.ProductId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
