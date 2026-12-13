using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Domain.Repositories;
using MediatR;

namespace Catalog.Application.Products.Commands.AssignProductCategories
{
    public sealed class AssignProductCategoriesCommandHandler : IRequestHandler<AssignProductCategoriesCommand>
    {
        private readonly IProductRepository _productRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly ProductCacheKeys _productCacheKeys;

        public AssignProductCategoriesCommandHandler(
            IProductRepository productRepository,
            ICategoryRepository categoryRepository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            ProductCacheKeys productCacheKeys)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _productCacheKeys = productCacheKeys;
        }

        public async Task Handle(AssignProductCategoriesCommand command, CancellationToken cancellationToken)
        {
            var product = await _productRepository.GetByIdAsync(command.StoreId, command.ProductId, cancellationToken);
            if (product is null)
                throw new ProductNotFoundException(command.ProductId);

            var categoryIds = command.CategoryIds
                .Where(x => x != Guid.Empty)
                .Distinct()
                .ToArray();

            foreach (var categoryId in categoryIds)
            {
                if (!await _categoryRepository.ExistsByIdAsync(command.StoreId, categoryId, cancellationToken))
                    throw new CategoryNotFoundException(categoryId);
            }

            product.AssignCategories(categoryIds);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _productCacheKeys.Detail(command.StoreId, command.ProductId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
