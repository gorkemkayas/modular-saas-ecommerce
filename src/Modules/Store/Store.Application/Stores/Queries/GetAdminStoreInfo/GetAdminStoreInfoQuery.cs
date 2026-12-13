using MediatR;
using Store.Application.DTOs;

namespace Store.Application.Stores.Queries.GetAdminStoreInfo;

public sealed record GetAdminStoreInfoQuery(Guid TenantId) : IRequest<StoreDto?>;
