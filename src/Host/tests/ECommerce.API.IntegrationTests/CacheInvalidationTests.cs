using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Messaging.Abstractions.Publishing;
using BuildingBlocks.Messaging.RabbitMQ.Connections;
using BuildingBlocks.Messaging.RabbitMQ.Consuming;
using BuildingBlocks.Messaging.RabbitMQ.DependencyInjection;
using Catalog.Application.Products.Caching;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Domain.Entities;
using Catalog.Domain.ValueObjects;
using Catalog.Infrastructure.Messaging;
using Catalog.Infrastructure.Persistence;
using DotNet.Testcontainers.Builders;
using ECommerce.API.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using StackExchange.Redis;
using Store.Application.Stores.Caching;
using Store.Infrastructure.Messaging;
using Store.Infrastructure.Persistance;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using StoreEntity = Store.Domain.Stores.Store;
using StoreSlug = Store.Domain.ValueObjects.Slug;

namespace ECommerce.API.IntegrationTests;

[TestClass]
public sealed class CacheInvalidationTests(TestContext context)
{
    private const string Queue = "integration.catalog";
    private const string EnvironmentName = "outbox-test";

    [TestMethod]
    [Timeout(180_000, CooperativeCancellation = true)]
    public async Task CommittedChanges_RecoverAfterAbandonedClaim_AndInvalidateRemoteCaches()
    {
        var token = context.CancellationToken;
        var password = Guid.NewGuid().ToString("N");
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine").WithPassword(password).Build();
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4.2.9-alpine")
            .WithUsername("test").WithPassword(password).Build();
        await using var redis = new ContainerBuilder("redis:8.2.11-alpine")
            .WithPortBinding(6379, true).WithCommand("redis-server", "--requirepass", password)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections")).Build();
        await Task.WhenAll(postgres.StartAsync(token), rabbit.StartAsync(token), redis.StartAsync(token));

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:Redis:Enabled"] = "true",
            ["Caching:Redis:Endpoints:0"] = $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}",
            ["Caching:Redis:Password"] = password,
            ["Messaging:RabbitMq:HostName"] = rabbit.Hostname,
            ["Messaging:RabbitMq:Port"] = rabbit.GetMappedPublicPort(5672).ToString(),
            ["Messaging:RabbitMq:UserName"] = "test",
            ["Messaging:RabbitMq:Password"] = password,
            ["Modules:Catalog:CacheInvalidationConsumer:Enabled"] = "true",
            ["Modules:Catalog:CacheInvalidationConsumer:QueueName"] = Queue,
            ["Modules:Catalog:CacheInvalidationConsumer:Retry:Delays:0"] = "00:00:00.200",
            ["Modules:Store:CacheInvalidationConsumer:Enabled"] = "true",
            ["Modules:Store:CacheInvalidationConsumer:QueueName"] = "integration.store",
            ["Modules:Catalog:Database:ConnectionString"] = postgres.GetConnectionString(),
            ["Modules:Store:Database:ConnectionString"] = new Npgsql.NpgsqlConnectionStringBuilder(
                postgres.GetConnectionString()) { Database = "store_test" }.ConnectionString,
            ["Modules:Catalog:Outbox:Enabled"] = "true",
            ["Modules:Store:Outbox:Enabled"] = "true"
        }).Build();

        await using var reader = new ServiceCollection().AddLogging()
            .AddCachingInfrastructure(config, EnvironmentName).BuildServiceProvider();
        await using var writer = new ServiceCollection().AddLogging()
            .AddCachingInfrastructure(config, EnvironmentName).BuildServiceProvider();
        var faults = new FaultInjector(writer.GetRequiredService<IDistributedCacheInvalidator>());
        var services = new ServiceCollection().AddLogging().AddRabbitMqMessaging(config)
            .AddSingleton(new CacheKey(EnvironmentName)).AddSingleton<IDistributedCacheInvalidator>(faults)
            .AddCatalogModule(config).AddStoreModule(config);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        var product = Product.CreateSimple(Guid.NewGuid(), "Old", Slug.Create("keyboard"), Sku.Create("KEY-1"));
        var store = StoreEntity.Create(Guid.NewGuid(), "Store", StoreSlug.Create("outbox-shop"));
        await SeedAndCommitAsync(host, product, store, token);

        var key = host.GetRequiredService<ProductCacheKeys>().Detail(product.StoreId, product.Id);
        var admin = host.GetRequiredService<StoreCacheKeys>().AdminStoreInfo(store.TenantId);
        var db = reader.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var memory = reader.GetRequiredService<IMemoryCache>();
        var cache = reader.GetRequiredService<ICacheService>();
        var policy = new CachePolicy(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5));
        await cache.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("old"), token);
        await cache.GetOrCreateAsync(admin, policy, _ => ValueTask.FromResult("pending"), token);
        await UntilAsync(async () => await db.KeyExistsAsync(key) && await db.KeyExistsAsync(admin), token);

        // Start the processors explicitly after topology is ready so the abandoned claim is deterministic.
        var consumers = host.GetServices<IHostedService>().Where(service =>
            service is RabbitMqIntegrationEventConsumer<CatalogCacheInvalidationConsumerIdentity>
                or RabbitMqIntegrationEventConsumer<StoreCacheInvalidationConsumerIdentity>);
        var workers = reader.GetServices<IHostedService>().Concat(consumers).ToArray();
        try
        {
            foreach (var worker in workers)
                await worker.StartAsync(token);
            var connection = await host.GetRequiredService<IRabbitMqConnectionProvider>()
                .GetConnectionAsync(RabbitMqConnectionRole.Consuming, token);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
            var origin = reader.GetRequiredService<CacheBackplaneContext>();
            await UntilAsync(async () =>
            {
                var counts = (RedisResult[]?)await db.ExecuteAsync("PUBSUB", "NUMSUB", origin.ChannelName);
                return counts is { Length: 2 } && (long)counts[1] == 1;
            }, token);
            // A passive declaration against a missing queue closes the channel. Use a fresh probe per attempt.
            await UntilAsync(async () =>
            {
                await using var probe = await connection.CreateChannelAsync(cancellationToken: token);
                try
                {
                    return await probe.ConsumerCountAsync(Queue, token) == 1 &&
                        await probe.ConsumerCountAsync("integration.store", token) == 1;
                }
                catch (RabbitMQ.Client.Exceptions.OperationInterruptedException ex) when (ex.ShutdownReason?.ReplyCode == 404)
                {
                    return false;
                }
            }, token);

            await using var scope = host.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<ModuleOutboxProcessor<CatalogDbContext, CatalogOutboxPublisherIdentity>>()
                .ProcessBatchAsync(token);
            await sp.GetRequiredService<ModuleOutboxProcessor<StoreDbContext, StoreOutboxPublisherIdentity>>()
                .ProcessBatchAsync(token);
            await UntilAsync(async () => !await db.KeyExistsAsync(key) && !await db.KeyExistsAsync(admin)
                && !memory.TryGetValue(key, out _) && !memory.TryGetValue(admin, out _), token);
            var row = await sp.GetRequiredService<CatalogDbContext>().OutboxMessages.AsNoTracking().SingleAsync(token);
            Assert.AreEqual(OutboxMessageStatus.Published, row.Status);
            Assert.AreEqual(2, row.AttemptCount);
            Assert.AreEqual(OutboxMessageStatus.Published,
                (await sp.GetRequiredService<StoreDbContext>().OutboxMessages.SingleAsync(token)).Status);
            Assert.AreEqual(2, faults.Attempts(key));

            var publisher = sp.GetRequiredService<IIntegrationEventPublisher<CatalogOutboxPublisherIdentity>>();
            var duplicate = new IntegrationMessage(row.Id, row.EventType, row.RoutingKey, row.Payload, row.OccurredOnUtc);
            await VerifyRacingPopulationAsync(cache, key, policy, publisher, duplicate, faults, db, memory, token);

            faults.FailPermanently = true;
            var beforeFailure = faults.Attempts(key);
            await publisher.PublishAsync(duplicate, token);
            var dlq = RabbitMqConsumerTopology.DeadLetterQueue(Queue);
            await UntilAsync(async () => await channel.MessageCountAsync(dlq, token) == 1, token);
            var dead = await channel.BasicGetAsync(dlq, autoAck: true, cancellationToken: token);
            Assert.AreEqual(row.Id.ToString("D"), dead?.BasicProperties.MessageId);
            Assert.AreEqual(beforeFailure + 2, faults.Attempts(key));
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            foreach (var worker in workers.Reverse())
                await worker.StopAsync(shutdown.Token);
        }
    }

    private static async Task SeedAndCommitAsync(ServiceProvider host, Product product, StoreEntity store,
        CancellationToken token)
    {
        await using var scope = host.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var catalog = sp.GetRequiredService<CatalogDbContext>();
        var stores = sp.GetRequiredService<StoreDbContext>();
        await catalog.Database.MigrateAsync(token);
        await stores.Database.MigrateAsync(token);
        catalog.Products.Add(product);
        stores.Stores.Add(store);
        await catalog.SaveChangesAsync(token);
        await stores.SaveChangesAsync(token);

        await using (var transaction = await catalog.Database.BeginTransactionAsync(token))
        {
            product.UpdateDetails("Rolled back", null, null);
            await catalog.SaveChangesAsync(token);
            Assert.AreEqual(1, await catalog.OutboxMessages.CountAsync(token));
            await transaction.RollbackAsync(token);
        }
        catalog.ChangeTracker.Clear();
        Assert.IsFalse(await catalog.OutboxMessages.AnyAsync(token));
        var persisted = await catalog.Products.SingleAsync(token);
        Assert.AreEqual("Old", persisted.Name);
        persisted.UpdateDetails("New", null, null);
        persisted.ChangeBrand(null);
        await using (var transaction = await stores.Database.BeginTransactionAsync(token))
        {
            store.Activate();
            await stores.SaveChangesAsync(token);
            Assert.AreEqual(1, await stores.OutboxMessages.CountAsync(token));
            await transaction.RollbackAsync(token);
        }
        stores.ChangeTracker.Clear();
        Assert.IsFalse(await stores.OutboxMessages.AnyAsync(token));
        var pending = await stores.Stores.SingleAsync(token);
        Assert.AreEqual(Store.Domain.Stores.StoreStatus.PendingPayment, pending.Status);
        pending.Activate();
        await catalog.SaveChangesAsync(token);
        await stores.SaveChangesAsync(token);

        // Simulate a worker disappearing after its claim, before publishing.
        var now = DateTime.UtcNow;
        var claimed = await sp.GetRequiredService<IModuleOutboxStore<CatalogDbContext>>()
            .ClaimAsync(Guid.NewGuid(), now, now.AddMilliseconds(100), 1, token);
        Assert.HasCount(1, claimed);
        await Task.Delay(150, token);
    }

    private static async Task VerifyRacingPopulationAsync(ICacheService cache, string key, CachePolicy policy,
        IIntegrationEventPublisher publisher, IntegrationMessage duplicate, FaultInjector faults,
        IDatabase db, IMemoryCache memory, CancellationToken token)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var population = cache.GetOrCreateAsync<string>(key, policy, ct =>
        {
            started.SetResult();
            return new ValueTask<string>(resume.Task.WaitAsync(ct));
        }, token);
        await started.Task.WaitAsync(token);
        await publisher.PublishAsync(duplicate, token);
        await UntilAsync(() => Task.FromResult(faults.Successes(key) == 2), token);
        resume.SetResult("captured before invalidation");
        await population;
        await UntilAsync(() => db.KeyExistsAsync(key), token);

        // A delayed event can evict a stale refill, but never writes a historical value.
        var change = JsonSerializer.Deserialize<ProductChangedIntegrationEvent>(duplicate.Payload, JsonSerializerOptions.Web)!;
        var older = change with { Id = Guid.NewGuid(), OccurredOnUtc = change.OccurredOnUtc.AddMinutes(-1) };
        await publisher.PublishAsync(duplicate with
        {
            Id = older.Id, OccurredOnUtc = older.OccurredOnUtc,
            Payload = JsonSerializer.Serialize(older, JsonSerializerOptions.Web)
        }, token);
        await UntilAsync(async () => !await db.KeyExistsAsync(key) && !memory.TryGetValue(key, out _), token);
        Assert.AreEqual("current", await cache.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("current"), token));
    }

    private static async Task UntilAsync(Func<Task<bool>> predicate, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (!await predicate().WaitAsync(timeout.Token))
            await Task.Delay(50, timeout.Token);
    }

    private sealed class FaultInjector(IDistributedCacheInvalidator inner) : IDistributedCacheInvalidator
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _attempts = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _successes = new();
        public volatile bool FailPermanently;
        public int Attempts(string key) => _attempts.GetValueOrDefault(key);
        public int Successes(string key) => _successes.GetValueOrDefault(key);

        public async ValueTask InvalidateAsync(string key, CancellationToken cancellationToken)
        {
            var attempt = _attempts.AddOrUpdate(key, 1, (_, count) => count + 1);
            if (FailPermanently || (key.Contains(":product-detail:", StringComparison.Ordinal) && attempt == 1))
                throw new TimeoutException("Simulated cache timeout.");

            await inner.InvalidateAsync(key, cancellationToken);
            _successes.AddOrUpdate(key, 1, (_, count) => count + 1);
        }
    }
}
