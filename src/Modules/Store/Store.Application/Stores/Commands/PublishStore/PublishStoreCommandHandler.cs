using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Abstractions;
using Store.Application.Stores.Caching;
using Store.Application.Exceptions;
using Store.Domain.Stores;

namespace Store.Application.Stores.Commands.PublishStore
{
    public sealed class PublishStoreCommandHandler : IRequestHandler<PublishStoreCommand>
    {
        private readonly IStoreRepository _repository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly StoreCacheKeys _cacheKeys;

        public PublishStoreCommandHandler(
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

        public async Task Handle(PublishStoreCommand command, CancellationToken cancellationToken)
        {
            var store = await _repository.GetByTenantIdAsync(command.TenantId, cancellationToken);
            if (store == null)
                throw new StoreNotFoundException(command.TenantId);

            store.Publish();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _cacheService.RemoveAsync(_cacheKeys.AdminStoreInfo(command.TenantId), cancellationToken);
        }
    }
}
