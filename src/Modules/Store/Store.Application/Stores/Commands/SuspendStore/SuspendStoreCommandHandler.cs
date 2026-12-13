using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Abstractions;
using Store.Application.Stores.Caching;
using Store.Application.Exceptions;
using Store.Domain.Stores;

namespace Store.Application.Stores.Commands.SuspendStore
{
    public sealed class SuspendStoreCommandHandler : IRequestHandler<SuspendStoreCommand>
    {
        private readonly IStoreRepository _storeRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly StoreCacheKeys _cacheKeys;

        public SuspendStoreCommandHandler(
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

        public async Task Handle(SuspendStoreCommand command, CancellationToken cancellationToken)
        {
            var store = await _storeRepository.GetByTenantIdAsync(command.TenantId, cancellationToken);
            if (store is null)
                throw new StoreNotFoundException(command.TenantId);

            store.Suspend();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _cacheService.RemoveAsync(_cacheKeys.AdminStoreInfo(command.TenantId), cancellationToken);
        }
    }
}
