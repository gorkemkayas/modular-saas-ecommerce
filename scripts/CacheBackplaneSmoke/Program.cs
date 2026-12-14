using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

const string environment = "Issue34Test";
const string scope = "00000000-0000-0000-0000-000000000034";
var keys = new CacheKey(environment);
var tenantId = Guid.Parse(scope);
var key = keys.ForTenantResource("catalog", 1, tenantId, "product-detail", tenantId);
var tag = keys.ForTenantCollection("catalog", 1, tenantId, "products");

var password = Environment.GetEnvironmentVariable("ISSUE34_REDIS_PASSWORD");
ArgumentException.ThrowIfNullOrWhiteSpace(password);
var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Caching:Redis:Enabled"] = "true",
    ["Caching:Redis:Endpoints:0"] = "redis-7000:7000",
    ["Caching:Redis:Password"] = password
}).Build();

var services = new ServiceCollection();
services.AddLogging();
services.AddCachingInfrastructure(configuration, environment);
await using var provider = services.BuildServiceProvider();
var context = provider.GetRequiredService<CacheBackplaneContext>();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));

switch (args)
{
    case ["listen"]:
        var connection = provider.GetRequiredService<IConnectionMultiplexer>();
        var subscription = await connection.GetSubscriber()
            .SubscribeAsync(RedisChannel.Literal(context.ChannelName)).WaitAsync(timeout.Token);
        try
        {
            Console.WriteLine($"READY {context.InstanceId:D}");
            var messages = new HashSet<Guid>();
            Guid? origin = null;
            foreach (var (kind, target) in new[] { ("key", key), ("tag", tag) })
            {
                var received = await subscription.ReadAsync(timeout.Token);
                var payload = received.Message.ToString();
                using var document = JsonDocument.Parse(payload);
                var root = document.RootElement;
                var messageId = root.GetProperty("messageId").GetGuid();
                var currentOrigin = root.GetProperty("originInstanceId").GetGuid();
                if (root.GetProperty("schemaVersion").GetInt32() != 1 ||
                    root.GetProperty("kind").GetString() != kind ||
                    root.GetProperty("target").GetString() != target ||
                    messageId == Guid.Empty || !messages.Add(messageId) ||
                    currentOrigin == Guid.Empty || currentOrigin == context.InstanceId ||
                    (origin is not null && origin != currentOrigin))
                {
                    throw new InvalidOperationException($"Unexpected {kind} notification.");
                }

                origin = currentOrigin;
                Console.WriteLine(payload);
            }
        }
        finally
        {
            await subscription.UnsubscribeAsync();
        }
        break;

    case ["publish"]:
        var cache = provider.GetRequiredService<ICacheService>();
        var policy = new CachePolicy(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        var taggedKey = keys.ForTenantCollection("catalog", 1, tenantId, "product-list");
        await cache.GetOrCreateAsync(key, policy, _ => ValueTask.FromResult("product"), timeout.Token);
        await cache.GetOrCreateAsync(taggedKey, policy, _ => ValueTask.FromResult("list"), timeout.Token, [tag]);
        Console.WriteLine($"PUBLISHER {context.InstanceId:D}");
        await cache.RemoveAsync(key, timeout.Token);
        await cache.RemoveByTagAsync(tag, timeout.Token);
        break;

    default:
        throw new ArgumentException("Use listen or publish.");
}
