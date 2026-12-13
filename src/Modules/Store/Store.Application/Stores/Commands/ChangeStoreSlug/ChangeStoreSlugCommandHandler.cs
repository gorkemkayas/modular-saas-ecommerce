using BuildingBlocks.Application.Abstractions.Caching;
using MediatR;
using Store.Application.Abstractions;
using Store.Application.Stores.Caching;
using Store.Application.Exceptions;
using Store.Domain.Stores;
using Store.Domain.ValueObjects;

namespace Store.Application.Stores.Commands.ChangeStoreSlug
{
    public sealed class ChangeStoreSlugCommandHandler : IRequestHandler<ChangeStoreSlugCommand>
    {
        private readonly IStoreRepository _storeRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICacheService _cacheService;
        private readonly StoreCacheKeys _cacheKeys;

        public ChangeStoreSlugCommandHandler(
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

        public async Task Handle(ChangeStoreSlugCommand command, CancellationToken cancellationToken = default)
        {
            var store = await _storeRepository.GetByTenantIdAsync(command.TenantId, cancellationToken);
            if (store is null)
                    throw new StoreNotFoundException(command.TenantId);

            var newSlug = Slug.Create(command.NewSlug);

            var isExist = await _storeRepository.ExistsBySlugAsync(newSlug, cancellationToken);
            if (isExist)
                throw new DuplicateStoreSlugException(newSlug.Value);

            store.ChangeSlug(newSlug);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _cacheService.RemoveAsync(_cacheKeys.AdminStoreInfo(command.TenantId), cancellationToken);

        }
    }
}
