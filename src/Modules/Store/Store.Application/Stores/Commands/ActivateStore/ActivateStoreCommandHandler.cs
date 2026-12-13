using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Abstractions;
using Store.Application.Stores.Caching;
using Store.Application.Exceptions;
using Store.Domain.Stores;

namespace Store.Application.Stores.Commands.ActivateStore
{
    public sealed class ActivateStoreCommandHandler : IRequestHandler<ActivateStoreCommand>
    {
        private readonly IStoreRepository _storeRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly StoreCacheKeys _cacheKeys;

        public ActivateStoreCommandHandler(
            IStoreRepository storeRepository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            StoreCacheKeys cacheKeys)
        {
            _storeRepository = storeRepository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _cacheKeys = cacheKeys;
        }

        public async Task Handle(ActivateStoreCommand command, CancellationToken cancellationToken)
        {
            var store = await _storeRepository.GetByTenantIdAsync(command.TenantId, cancellationToken);
            if (store is null)
                throw new StoreNotFoundException(command.TenantId);

            store.Activate();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _cacheService.RemoveAsync(_cacheKeys.AdminStoreInfo(command.TenantId), cancellationToken);
        }
    }
}
