using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions.Queries;
using Catalog.Application.Caching;
using Catalog.Application.Categories.Caching;
using Catalog.Application.Categories.DTOs;
using MediatR;

namespace Catalog.Application.Categories.Queries.GetCategoryTree
{
    public sealed class GetCategoryTreeQueryHandler : IRequestHandler<GetCategoryTreeQuery, IReadOnlyCollection<CategoryTreeNodeDto>>
    {
        private readonly ICategoryReadService _categoryReadService;
        private readonly ICacheService _cacheService;
        private readonly CategoryCacheKeys _categoryCacheKeys;
        private readonly CatalogCachePolicies _cachePolicies;

        public GetCategoryTreeQueryHandler(
            ICategoryReadService categoryReadService,
            ICacheService cacheService,
            CategoryCacheKeys categoryCacheKeys,
            CatalogCachePolicies cachePolicies)
        {
            _categoryReadService = categoryReadService;
            _cacheService = cacheService;
            _categoryCacheKeys = categoryCacheKeys;
            _cachePolicies = cachePolicies;
        }

        public async Task<IReadOnlyCollection<CategoryTreeNodeDto>> Handle(
            GetCategoryTreeQuery query, CancellationToken cancellationToken)
        {
            var key = _categoryCacheKeys.Tree(query.StoreId);
            return await _cacheService.GetOrCreateAsync(
                key,
                _cachePolicies.CategoryTree,
                ct => new ValueTask<IReadOnlyCollection<CategoryTreeNodeDto>>(_categoryReadService.GetTreeAsync(query.StoreId, ct)),
                cancellationToken);
        }
    }
}
