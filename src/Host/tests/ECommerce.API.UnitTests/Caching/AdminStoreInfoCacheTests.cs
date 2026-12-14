using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using ECommerce.API.Extensions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Store.Application.DTOs;
using Store.Application.Stores.Queries.GetAdminStoreInfo;
using Store.Application.Stores.Queries.GetStoreByTenantId;
using Store.Domain.Stores;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class AdminStoreInfoCacheTests
{
    [TestMethod]
    public async Task Handle_ReusesSuccessfulReadsPerTenantAndDoesNotCacheMissingStores()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var dto = new StoreDto(Guid.NewGuid(), tenantId, "Test store", "test-store", null, null,
            StoreStatus.PendingPayment, IsPublished: false);
        var sender = new Mock<ISender>(MockBehavior.Strict);
        sender.Setup(x => x.Send(new GetStoreByTenantIdQuery(tenantId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);
        sender.Setup(x => x.Send(new GetStoreByTenantIdQuery(otherTenantId), It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreDto?)null);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:Policies:Store:AdminStoreInfo:LocalExpiration"] = "00:00:30",
            ["Caching:Policies:Store:AdminStoreInfo:DistributedExpiration"] = "00:05:00"
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new CacheKey("test"));
        services.AddCachingInfrastructure(configuration);
        services.AddStoreModule(configuration);
        services.AddSingleton(sender.Object);
        services.AddTransient<GetAdminStoreInfoQueryHandler>();
        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<GetAdminStoreInfoQueryHandler>();
        var query = new GetAdminStoreInfoQuery(tenantId);
        var otherQuery = new GetAdminStoreInfoQuery(otherTenantId);

        Assert.AreEqual(dto, await handler.Handle(query, CancellationToken.None));
        Assert.AreEqual(dto, await handler.Handle(query, CancellationToken.None));
        Assert.IsNull(await handler.Handle(otherQuery, CancellationToken.None));
        Assert.IsNull(await handler.Handle(otherQuery, CancellationToken.None));

        sender.Verify(x => x.Send(new GetStoreByTenantIdQuery(tenantId), It.IsAny<CancellationToken>()), Times.Once);
        sender.Verify(x => x.Send(new GetStoreByTenantIdQuery(otherTenantId), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
