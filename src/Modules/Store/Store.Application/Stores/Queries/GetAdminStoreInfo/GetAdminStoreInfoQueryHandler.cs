using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Caching;
using Store.Application.DTOs;
using Store.Application.Exceptions;
using Store.Application.Stores.Caching;
using Store.Application.Stores.Queries.GetStoreByTenantId;

namespace Store.Application.Stores.Queries.GetAdminStoreInfo;

public sealed class GetAdminStoreInfoQueryHandler(
    ISender sender,
    ICacheService cacheService,
    StoreCacheKeys cacheKeys,
    StoreCachePolicies cachePolicies) : IRequestHandler<GetAdminStoreInfoQuery, StoreDto?>
{
    public async Task<StoreDto?> Handle(GetAdminStoreInfoQuery query, CancellationToken cancellationToken)
    {
        var key = cacheKeys.AdminStoreInfo(query.TenantId);

        try
        {
            return await cacheService.GetOrCreateAsync<StoreDto>(
                key,
                cachePolicies.AdminStoreInfo,
                async ct =>
                {
                    var store = await sender.Send(new GetStoreByTenantIdQuery(query.TenantId), ct);
                    return store ?? throw new StoreNotFoundException(query.TenantId);
                },
                cancellationToken);
        }
        catch (StoreNotFoundException)
        {
            return null;
        }
    }
}
