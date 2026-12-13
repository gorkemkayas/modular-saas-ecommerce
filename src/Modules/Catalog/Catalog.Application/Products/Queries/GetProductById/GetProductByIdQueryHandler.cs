using BuildingBlocks.Application.Abstractions.Caching;
using Catalog.Application.Abstractions.Queries;
using Catalog.Application.Caching;
using Catalog.Application.Exceptions;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.DTOs;
using MediatR;

namespace Catalog.Application.Products.Queries.GetProductById
{
    public sealed class GetProductByIdQueryHandler : IRequestHandler<GetProductByIdQuery, ProductDto?>
    {
        private readonly IProductReadService _productReadService;
        private readonly ICacheService _cacheService;
        private readonly ProductCacheKeys _productCacheKeys;
        private readonly CatalogCachePolicies _cachePolicies;

        public GetProductByIdQueryHandler(
            IProductReadService productReadService,
            ICacheService cacheService,
            ProductCacheKeys productCacheKeys,
            CatalogCachePolicies cachePolicies)
        {
            _productReadService = productReadService;
            _cacheService = cacheService;
            _productCacheKeys = productCacheKeys;
            _cachePolicies = cachePolicies;
        }

        public async Task<ProductDto?> Handle(GetProductByIdQuery query, CancellationToken cancellationToken)
        {
            var key = _productCacheKeys.Detail(query.StoreId, query.ProductId);

            try
            {
                return await _cacheService.GetOrCreateAsync(
                    key,
                    _cachePolicies.ProductDetail,
                    async ct =>
                    {
                        var product = await _productReadService.GetByIdAsync(
                            query.StoreId,
                            query.ProductId,
                            ct);

                        return product ?? throw new ProductNotFoundException(query.ProductId);
                    },
                    cancellationToken);

            }
            catch (ProductNotFoundException)
            {
                return null;
            }
        }
    }
}
