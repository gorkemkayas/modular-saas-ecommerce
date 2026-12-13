using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Exceptions;
using Catalog.Domain.Repositories;
using MediatR;

namespace Catalog.Application.Categories.Commands.DeactivateCategory
{
    public sealed class DeactivateCategoryCommandHandler : IRequestHandler<DeactivateCategoryCommand>
    {
        private readonly ICategoryRepository _categoryRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly CategoryCacheKeys _categoryCacheKeys;

        public DeactivateCategoryCommandHandler(
            ICategoryRepository categoryRepository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            CategoryCacheKeys categoryCacheKeys)
        {
            _categoryRepository = categoryRepository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _categoryCacheKeys = categoryCacheKeys;
        }

        public async Task Handle(DeactivateCategoryCommand command, CancellationToken cancellationToken)
        {
            var category = await _categoryRepository.GetByIdAsync(command.StoreId, command.CategoryId, cancellationToken);
            if (category is null)
                throw new CategoryNotFoundException(command.CategoryId);

            category.Deactivate();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _categoryCacheKeys.Tree(command.StoreId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
