using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Abstractions;
using Store.Application.Stores.Caching;
using Store.Application.Exceptions;
using Store.Domain.Stores;

namespace Store.Application.Stores.Commands.UnpublishStore
{
    public sealed class UnpublishStoreCommandHandler : IRequestHandler<UnpublishStoreCommand>
    {
        private readonly IStoreRepository _repository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly StoreCacheKeys _cacheKeys;

        public UnpublishStoreCommandHandler(
            IStoreRepository repository,
            IUnitOfWork unitOfWork,
            ICacheService cacheService,
            StoreCacheKeys cacheKeys)
        {
            _repository = repository;
            _unitOfWork = unitOfWork;
            _cacheService = cacheService;
            _cacheKeys = cacheKeys;
        }

        public async Task Handle(UnpublishStoreCommand command, CancellationToken cancellationToken)
        {
            var store = await _repository.GetByTenantIdAsync(command.TenantId, cancellationToken);
            if (store == null)
                throw new StoreNotFoundException(command.TenantId);

            store.Unpublish();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _cacheService.RemoveAsync(_cacheKeys.AdminStoreInfo(command.TenantId), cancellationToken);
        }
    }
}
