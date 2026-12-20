using System.Data.Common;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Catalog.Application.Products.Caching;
using Catalog.Application.Products.Commands.UpdateProductDetails;
using Catalog.Application.Products.Queries.GetProductById;
using Catalog.Domain.Entities;
using Catalog.Domain.ValueObjects;
using Catalog.Infrastructure.DependencyInjection;
using Catalog.Infrastructure.Persistence;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Testcontainers.PostgreSql;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

[TestClass]
public sealed partial class CatalogCacheIntegrationTests
{
    private const int RedisPort = 6379;
    private static readonly string RedisPassword = Guid.NewGuid().ToString("N");
    private static PostgreSqlContainer _postgres = null!;
    private static IContainer _redis = null!;

    [ClassInitialize]
    public static async Task StartServicesAsync(TestContext context)
    {
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("catalog_integration_tests")
            .WithUsername("postgres")
            .WithPassword(Guid.NewGuid().ToString("N"))
            .Build();
        _redis = new ContainerBuilder("redis:8.2.11-alpine")
            .WithPortBinding(RedisPort, assignRandomHostPort: true)
            .WithCommand("redis-server", "--requirepass", RedisPassword)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
            .Build();

        await Task.WhenAll(_postgres.StartAsync(context.CancellationToken), _redis.StartAsync(context.CancellationToken));
        await using var provider = BuildProvider("00:01:00", "00:05:00");
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CatalogDbContext>()
            .Database.EnsureCreatedAsync(context.CancellationToken);
    }

    [ClassCleanup]
    public static async Task StopServicesAsync()
    {
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());
    }

    [TestMethod]
    public async Task ReadAndUpdate_UseBothCacheLayersAndInvalidateAfterSave()
    {
        await using var writer = BuildProvider("00:01:00", "00:05:00");
        await using var reader = BuildProvider("00:01:00", "00:05:00");
        var product = await SeedProductAsync(writer);
        var key = writer.GetRequiredService<ProductCacheKeys>().Detail(product.StoreId, product.Id);
        var redis = writer.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var writerReads = writer.GetRequiredService<ReadCounter>();
        var readerReads = reader.GetRequiredService<ReadCounter>();

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        Assert.AreEqual(product.Name, await ReadNameAsync(writer, product));
        Assert.IsGreaterThan(0, writerReads.Count);
        Assert.IsTrue(await redis.KeyExistsAsync(key));

        var readsAfterMiss = writerReads.Count;
        Assert.AreEqual(product.Name, await ReadNameAsync(writer, product));
        Assert.AreEqual(readsAfterMiss, writerReads.Count);

        Assert.AreEqual(product.Name, await ReadNameAsync(reader, product));
        Assert.AreEqual(0, readerReads.Count);

        const string updatedName = "Updated keyboard";
        await using (var scope = writer.CreateAsyncScope())
        {
            var command = new UpdateProductDetailsCommand(product.StoreId, product.Id, updatedName, null, null, null);
            await scope.ServiceProvider.GetRequiredService<UpdateProductDetailsCommandHandler>()
                .Handle(command, CancellationToken.None);
        }

        Assert.IsFalse(await redis.KeyExistsAsync(key));
        var readsAfterUpdate = writerReads.Count;
        Assert.AreEqual(updatedName, await ReadNameAsync(writer, product));
        Assert.IsGreaterThan(readsAfterUpdate, writerReads.Count);
        await using var coldReader = BuildProvider("00:01:00", "00:05:00");
        Assert.AreEqual(updatedName, await ReadNameAsync(coldReader, product));
        Assert.AreEqual(0, coldReader.GetRequiredService<ReadCounter>().Count);
    }

    [TestMethod]
    public async Task Read_ExpiresLocalAndDistributedEntries()
    {
        await using var provider = BuildProvider("00:00:02", "00:00:06");
        var localProduct = await SeedProductAsync(provider);
        var distributedProduct = await SeedProductAsync(provider);
        var keys = provider.GetRequiredService<ProductCacheKeys>();
        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var reads = provider.GetRequiredService<ReadCounter>();

        Assert.AreEqual(localProduct.Name, await ReadNameAsync(provider, localProduct));
        var localKey = keys.Detail(localProduct.StoreId, localProduct.Id);
        Assert.IsTrue(await redis.KeyDeleteAsync(localKey));
        var readsBeforeLocalHit = reads.Count;
        Assert.AreEqual(localProduct.Name, await ReadNameAsync(provider, localProduct));
        Assert.AreEqual(readsBeforeLocalHit, reads.Count);
        await WaitUntilAsync(async () =>
        {
            Assert.AreEqual(localProduct.Name, await ReadNameAsync(provider, localProduct));
            return reads.Count > readsBeforeLocalHit;
        });

        Assert.AreEqual(distributedProduct.Name, await ReadNameAsync(provider, distributedProduct));
        var distributedKey = keys.Detail(distributedProduct.StoreId, distributedProduct.Id);
        var ttl = await redis.KeyTimeToLiveAsync(distributedKey);
        Assert.IsTrue(ttl > TimeSpan.Zero && ttl <= TimeSpan.FromSeconds(6));
        await WaitUntilAsync(async () => !await redis.KeyExistsAsync(distributedKey));

        await using var coldReader = BuildProvider("00:00:02", "00:00:06");
        Assert.AreEqual(distributedProduct.Name, await ReadNameAsync(coldReader, distributedProduct));
        Assert.IsGreaterThan(0, coldReader.GetRequiredService<ReadCounter>().Count);
    }

    private static ServiceProvider BuildProvider(string localExpiration, string distributedExpiration, string? environment = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Modules:Catalog:Database:ConnectionString"] = _postgres.GetConnectionString(),
            ["Caching:Redis:Enabled"] = "true",
            ["Caching:Redis:Endpoints:0"] = $"{_redis.Hostname}:{_redis.GetMappedPublicPort(RedisPort)}",
            ["Caching:Redis:Password"] = RedisPassword,
            ["Caching:Policies:Catalog:ProductDetail:LocalExpiration"] = localExpiration,
            ["Caching:Policies:Catalog:ProductDetail:DistributedExpiration"] = distributedExpiration,
            ["Caching:Policies:Catalog:CategoryTree:LocalExpiration"] = "00:01:00",
            ["Caching:Policies:Catalog:CategoryTree:DistributedExpiration"] = "00:15:00"
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new CacheKey("integration-test"));
        services.AddCachingInfrastructure(configuration, environment);
        services.AddCatalogInfrastructure(configuration);
        services.AddSingleton<ReadCounter>();
        services.AddDbContext<CatalogDbContext>(
            (sp, options) => options.AddInterceptors(sp.GetRequiredService<ReadCounter>()));
        services.AddScoped<GetProductByIdQueryHandler>();
        services.AddScoped<UpdateProductDetailsCommandHandler>();
        AddCategoryTestServices(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static async Task<Product> SeedProductAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var product = Product.CreateSimple(Guid.NewGuid(), "Keyboard", Slug.Create("keyboard"), Sku.Create("KEY-001"));
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private static async Task<string?> ReadNameAsync(ServiceProvider provider, Product product)
    {
        await using var scope = provider.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetProductByIdQueryHandler>();
        var result = await handler.Handle(new GetProductByIdQuery(product.StoreId, product.Id), CancellationToken.None);
        return result?.Name;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!await condition().WaitAsync(timeout.Token))
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
    }

    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                Count++;

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
