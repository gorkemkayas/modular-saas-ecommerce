using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products;
using Catalog.Domain.Repositories;
using MediatR;
using Subscription.Contracts;

namespace Catalog.Application.Products.Commands.AddProductMedia
{
    public sealed class AddProductMediaCommandHandler : IRequestHandler<AddProductMediaCommand>
    {
        private readonly IProductRepository _productRepository;
        private readonly ISubscriptionModuleApi _subscriptionModuleApi;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly ProductCacheKeys _productCacheKeys;

        public AddProductMediaCommandHandler(
            IProductRepository productRepository,
            ISubscriptionModuleApi subscriptionModuleApi,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            ProductCacheKeys productCacheKeys)
        {
            _productRepository = productRepository;
            _subscriptionModuleApi = subscriptionModuleApi;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _productCacheKeys = productCacheKeys;
        }

        public async Task Handle(AddProductMediaCommand command, CancellationToken cancellationToken)
        {
            var product = await _productRepository.GetByIdAsync(command.StoreId, command.ProductId, cancellationToken);
            if (product is null)
                throw new ProductNotFoundException(command.ProductId);

            await CatalogSubscriptionGuard.EnsureCanAddProductMediaAsync(
                command.StoreId,
                product.MediaItems.Count,
                _subscriptionModuleApi,
                cancellationToken);

            product.AddMedia(
                command.MediaType,
                command.Url,
                command.AltText,
                command.IsMain,
                command.SortOrder,
                command.ProductVariantId);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _productCacheKeys.Detail(command.StoreId, command.ProductId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
