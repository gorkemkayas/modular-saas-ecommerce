using System.Collections.Concurrent;
using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Application.Extensions;
using Catalog.Application.Categories.Caching;
using Catalog.Domain.Entities;
using Catalog.Domain.ValueObjects;
using Catalog.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Order.Application.Events;
using Order.Infrastructure.Persistence;
using Payment.Infrastructure.Persistence;
using Shipment.Infrastructure.Persistence;
using StackExchange.Redis;

if (args is ["seed"])
{
    var connectionString = RequiredEnvironment("ISSUE33_CATALOG_DB");
    var options = new DbContextOptionsBuilder<CatalogDbContext>().UseNpgsql(connectionString).Options;
    await using var context = new CatalogDbContext(options);
    await context.Database.EnsureCreatedAsync();

    var cacheKeys = new CategoryCacheKeys(new CacheKey("RedisClusterTest"));
    var fixtures = Enumerable.Range(1, 48).Select(tenantId =>
    {
        var storeId = TenantIdConverter.ToGuid(tenantId);
        var category = Category.Create(storeId, $"Category {tenantId}", Slug.Create($"category-{tenantId}"));
        context.Categories.Add(category);
        return new { tenantId, categoryId = category.Id, key = cacheKeys.Tree(storeId), category.Name };
    }).ToArray();

    await context.SaveChangesAsync();
    var orderOptions = new DbContextOptionsBuilder<OrderDbContext>()
        .UseNpgsql(RequiredEnvironment("ISSUE33_ORDER_DB")).Options;
    // These outbox workers start with the API and need their empty module schemas.
    using var services = new ServiceCollection()
        .AddLogging()
        .AddMediatR(options => options.RegisterServicesFromAssemblyContaining<OrderDomainEventDispatcher>())
        .BuildServiceProvider();
    var dispatcher = new OrderDomainEventDispatcher(services.GetRequiredService<IPublisher>());
    await using var orderContext = new OrderDbContext(orderOptions, dispatcher);
    await orderContext.Database.EnsureCreatedAsync();
    await using var paymentContext = new PaymentDbContext(
        new DbContextOptionsBuilder<PaymentDbContext>().UseNpgsql(RequiredEnvironment("ISSUE33_PAYMENT_DB")).Options);
    await paymentContext.Database.EnsureCreatedAsync();
    await using var shipmentContext = new ShipmentDbContext(
        new DbContextOptionsBuilder<ShipmentDbContext>().UseNpgsql(RequiredEnvironment("ISSUE33_SHIPMENT_DB")).Options);
    await shipmentContext.Database.EnsureCreatedAsync();

    Console.WriteLine(JsonSerializer.Serialize(fixtures));
    return;
}

var configuration = new ConfigurationOptions
{
    Password = Environment.GetEnvironmentVariable("REDISCLI_AUTH"),
    ConnectTimeout = 5000,
    AsyncTimeout = 1500,
    ConnectRetry = 2,
    DefaultDatabase = 0
};
configuration.EndPoints.Add("redis-7000", 7000);
using var multiplexer = await ConnectionMultiplexer.ConnectAsync(configuration);
var database = multiplexer.GetDatabase();
var slotMoves = new ConcurrentDictionary<int, int>();
multiplexer.HashSlotMoved += (_, move) => slotMoves.AddOrUpdate(move.HashSlot, 1, (_, count) => count + 1);
Console.WriteLine("ready");

while (await Console.In.ReadLineAsync() is { } key)
{
    try
    {
        var value = await database.StringGetAsync(key);
        var moves = slotMoves.GetValueOrDefault(multiplexer.HashSlot(key));
        Console.WriteLine(JsonSerializer.Serialize(new { Value = (string?)value, SlotMoves = moves }));
    }
    catch (Exception exception) when (exception is RedisException or TimeoutException)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Error = exception.GetType().Name }));
    }
}

static string RequiredEnvironment(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Missing {name}.");
