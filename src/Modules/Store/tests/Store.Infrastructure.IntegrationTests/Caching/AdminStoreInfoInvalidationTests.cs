using System.Text.Json;
using Store.Contracts.IntegrationEvents;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using DotNet.Testcontainers.Builders;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Store.Application.Abstractions;
using Store.Application.Caching;
using Store.Application.DTOs;
using Store.Application.Stores.Caching;
using Store.Application.Stores.Commands.ActivateStore;
using Store.Application.Stores.Commands.ArchiveStore;
using Store.Application.Stores.Commands.ChangeStoreSlug;
using Store.Application.Stores.Commands.DeletePendingStore;
using Store.Application.Stores.Commands.PublishStore;
using Store.Application.Stores.Commands.SuspendStore;
using Store.Application.Stores.Commands.UnpublishStore;
using Store.Application.Stores.Commands.UpdateStoreProfile;
using Store.Application.Stores.Queries.GetAdminStoreInfo;
using Store.Domain.Stores;
using Store.Domain.ValueObjects;
using Store.Infrastructure.Persistance;
using Store.Infrastructure.Persistance.Repositories;
using Testcontainers.PostgreSql;
using StoreEntity = Store.Domain.Stores.Store;

namespace Store.Infrastructure.IntegrationTests.Caching;

[TestClass]
public sealed class AdminStoreInfoInvalidationTests
{
    private const int RedisPort = 6379;
    private const string EnvironmentName = "integration-test";

    [TestMethod]
    public async Task AdminStoreInfo_RefreshesAfterAllEightStoreWrites()
    {
        var redisPassword = Guid.NewGuid().ToString("N");
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("store_cache_tests")
            .WithUsername("postgres")
            .WithPassword(Guid.NewGuid().ToString("N"))
            .Build();
        await using var redisContainer = new ContainerBuilder("redis:8.2.11-alpine")
            .WithPortBinding(RedisPort, assignRandomHostPort: true)
            .WithCommand("redis-server", "--requirepass", redisPassword)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
            .Build();
        await Task.WhenAll(postgres.StartAsync(), redisContainer.StartAsync());

        var redisEndpoint = $"{redisContainer.Hostname}:{redisContainer.GetMappedPublicPort(RedisPort)}";
        await using var provider = BuildProvider(postgres.GetConnectionString(), redisEndpoint, redisPassword);
        var tenantId = Guid.NewGuid();
        var pendingTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        await using (var scope = provider.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await database.Database.EnsureCreatedAsync();
            database.Stores.AddRange(
                StoreEntity.Create(tenantId, "Test store", Slug.Create("test-store")),
                StoreEntity.Create(pendingTenantId, "Pending store", Slug.Create("pending-store")),
                StoreEntity.Create(otherTenantId, "Other store", Slug.Create("other-store")));
            await database.SaveChangesAsync();
        }

        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var otherKey = ExpectedKey(otherTenantId);
        Assert.AreEqual("Other store", (await ReadAsync(provider, otherTenantId))?.Name);
        await WaitForRedisEntryAsync(redis, otherKey);

        var initial = await ReadAsync(provider, tenantId);
        Assert.IsNotNull(initial);
        Assert.AreEqual(StoreStatus.PendingPayment, initial.Status);
        var expectedProfile = initial with { Name = "Updated store", Description = "Updated description" };
        var expectedSlug = expectedProfile with { Slug = "updated-store" };
        var expectedActive = expectedSlug with { Status = StoreStatus.Active };
        var expectedPublished = expectedActive with { IsPublished = true };
        var expectedSuspended = expectedActive with { Status = StoreStatus.Suspended };
        var expectedArchived = expectedSuspended with { Status = StoreStatus.Archived };
        (IRequest Command, StoreDto Expected)[] writes =
        [
            (new UpdateStoreProfileCommand(tenantId, "Updated store", "Updated description", null), expectedProfile),
            (new ChangeStoreSlugCommand(tenantId, "updated-store"), expectedSlug),
            (new ActivateStoreCommand(tenantId), expectedActive),
            (new PublishStoreCommand(tenantId), expectedPublished),
            (new UnpublishStoreCommand(tenantId), expectedActive),
            (new SuspendStoreCommand(tenantId), expectedSuspended),
            (new ArchiveStoreCommand(tenantId), expectedArchived)
        ];

        foreach (var (command, expected) in writes)
        {
            await VerifyWriteAsync(provider, redis, tenantId, otherKey, command, expected);
        }

        Assert.AreEqual(StoreStatus.PendingPayment, (await ReadAsync(provider, pendingTenantId))?.Status);
        await VerifyWriteAsync(provider, redis, pendingTenantId, otherKey, new DeletePendingStoreCommand(pendingTenantId), null);

        await using var verification = provider.CreateAsyncScope();
        var db = verification.ServiceProvider.GetRequiredService<StoreDbContext>();
        var messages = await db.OutboxMessages.AsNoTracking().ToListAsync();
        var changes = messages.Select(row =>
            JsonSerializer.Deserialize<StoreChangedIntegrationEvent>(row.Payload, JsonSerializerOptions.Web)!).ToList();
        CollectionAssert.AreEquivalent(Enum.GetValues<StoreChangeKind>(), changes.Select(x => x.Kind).ToArray());
        foreach (var change in changes)
        {
            var expectedTenant = change.Kind == StoreChangeKind.PendingStoreDeleted ? pendingTenantId : tenantId;
            Assert.AreEqual(expectedTenant, change.TenantId);
            Assert.AreNotEqual(expectedTenant, change.StoreId);
            Assert.AreEqual(change.StoreId, messages.Single(x => x.Id == change.Id).StoreId);
        }
    }

    private static async Task VerifyWriteAsync(
        ServiceProvider provider, IDatabase redis, Guid tenantId, string otherKey, IRequest command, StoreDto? expected)
    {
        var key = ExpectedKey(tenantId);
        await WaitForRedisEntryAsync(redis, key);
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(command);
        }

        var commandName = command.GetType().Name;
        Assert.IsFalse(await redis.KeyExistsAsync(key), commandName);
        Assert.IsTrue(await redis.KeyExistsAsync(otherKey), commandName);
        Assert.AreEqual(expected, await ReadAsync(provider, tenantId), commandName);
    }

    private static async Task<StoreDto?> ReadAsync(ServiceProvider provider, Guid tenantId)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetAdminStoreInfoQuery(tenantId));
    }

    private static async Task WaitForRedisEntryAsync(IDatabase redis, string key)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await redis.KeyExistsAsync(key).WaitAsync(timeout.Token))
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
    }

    private static string ExpectedKey(Guid tenantId)
    {
        return $"ecommerce:{EnvironmentName}:store:v1:tenant:{tenantId:D}:admin-store-info";
    }

    private static ServiceProvider BuildProvider(string postgresConnectionString, string redisEndpoint, string redisPassword)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:Redis:Enabled"] = "true",
            ["Caching:Redis:Endpoints:0"] = redisEndpoint,
            ["Caching:Redis:Password"] = redisPassword
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCachingInfrastructure(configuration);
        services.AddSingleton(new CacheKey(EnvironmentName));
        services.AddSingleton<StoreCacheKeys>();
        services.AddSingleton(new StoreCachePolicies(new CachePolicy(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5))));
        services.AddDbContext<StoreDbContext>(options => options.UseNpgsql(postgresConnectionString));
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<StoreDbContext>());
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<GetAdminStoreInfoQuery>());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
