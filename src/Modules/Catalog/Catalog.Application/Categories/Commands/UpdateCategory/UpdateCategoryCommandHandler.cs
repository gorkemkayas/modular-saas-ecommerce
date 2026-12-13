using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Exceptions;
using Catalog.Domain.Repositories;
using Catalog.Domain.ValueObjects;
using MediatR;

namespace Catalog.Application.Categories.Commands.UpdateCategory
{
    public sealed class UpdateCategoryCommandHandler : IRequestHandler<UpdateCategoryCommand>
    {
        private readonly ICategoryRepository _categoryRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly CategoryCacheKeys _categoryCacheKeys;

        public UpdateCategoryCommandHandler(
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

        public async Task Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
        {
            var category = await _categoryRepository.GetByIdAsync(command.StoreId, command.CategoryId, cancellationToken);
            if (category is null)
                throw new CategoryNotFoundException(command.CategoryId);

            var slug = Slug.Create(command.Slug);

            if (await _categoryRepository.ExistsBySlugAsync(
                    command.StoreId,
                    slug,
                    command.CategoryId,
                    cancellationToken))
            {
                throw new DuplicateCategorySlugException(slug.Value);
            }

            category.Rename(command.Name);
            category.ChangeSlug(slug);
            category.ChangeDescription(command.Description);
            category.ChangeImageUrl(command.ImageUrl);
            category.SetSortOrder(command.SortOrder);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var key = _categoryCacheKeys.Tree(command.StoreId);
            await _cacheService.RemoveAsync(key, cancellationToken);
        }
    }
}
