using System.Net;
using System.Security.Claims;
using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Infrastructure.Extensions.Authentication;
using BuildingBlocks.Infrastructure.Extensions.Middleware;
using BuildingBlocks.Infrastructure.RateLimiting;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using ECommerce.API.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ECommerce.API.IntegrationTests;

[TestClass]
public sealed class TokenBucketScriptTests(TestContext context)
{
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task Script_RefillsConsumesAndExpiresBucketsOnRedis()
    {
        var cancellationToken = context.CancellationToken;
        await using var redis = CreateRedisContainer();
        await redis.StartAsync(cancellationToken);

        using var connection = await ConnectionMultiplexer.ConnectAsync(
            $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}");
        var database = connection.GetDatabase();
        using var stream = typeof(RateLimitingOptions).Assembly.GetManifestResourceStream(
            "BuildingBlocks.Infrastructure.RateLimiting.TokenBucket.lua")
            ?? throw new InvalidOperationException("The token bucket script resource was not found.");
        using var reader = new StreamReader(stream);
        var script = await reader.ReadToEndAsync(cancellationToken);

        var invalidDuration = await Assert.ThrowsExactlyAsync<RedisServerException>(() =>
            EvaluateAsync(database, script, "bucket:unsupported-duration", capacity: 1, refillRate: 1e-12));
        Assert.Contains("expiration exceeds the supported range", invalidDuration.Message);
        Assert.IsFalse(await database.KeyExistsAsync("bucket:unsupported-duration"));

        var burst = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => EvaluateAsync(database, script, "bucket:burst", capacity: 3, refillRate: 0.01)));
        Assert.AreEqual(3, burst.Count(result => result.Allowed));
        Assert.IsTrue(burst.Where(result => !result.Allowed)
            .All(result => result.RetryMs is > 0 and <= 100_000));

        await SeedBucketAsync(database, "bucket:refill", tokens: 0.4, timeOffsetMs: -2_000);
        var refilled = await EvaluateAsync(database, script, "bucket:refill", capacity: 3, refillRate: 0.5);
        Assert.IsTrue(refilled.Allowed);
        Assert.AreEqual(0L, refilled.RetryMs);
        var balance = (double)await database.HashGetAsync("bucket:refill", "tokens");
        Assert.IsTrue(balance is >= 0.39 and < 1, $"Unexpected refill balance: {balance}.");

        await SeedBucketAsync(database, "bucket:fractional", tokens: 0.4, timeOffsetMs: 0);
        var fractional = await EvaluateAsync(database, script, "bucket:fractional", capacity: 3, refillRate: 0.1);
        Assert.IsFalse(fractional.Allowed);
        Assert.IsTrue(fractional.RetryMs is > 5_000 and <= 6_000);

        var futureRefillMs = await SeedBucketAsync(database, "bucket:rollback", tokens: 0.5, timeOffsetMs: 10_000);
        var rejected = await EvaluateAsync(database, script, "bucket:rollback", capacity: 2, refillRate: 0.1);
        Assert.IsFalse(rejected.Allowed);
        Assert.IsTrue(rejected.RetryMs is > 5_000 and <= 15_000);
        Assert.AreEqual(futureRefillMs, (long)await database.HashGetAsync("bucket:rollback", "lastRefillMs"));
        Assert.AreEqual(0.5, (double)await database.HashGetAsync("bucket:rollback", "tokens"));
        var rollbackTtl = await database.KeyTimeToLiveAsync("bucket:rollback");
        Assert.IsTrue(rollbackTtl > TimeSpan.FromSeconds(15) && rollbackTtl <= TimeSpan.FromSeconds(25));

        const string expiringKey = "bucket:expiry";
        Assert.IsTrue((await EvaluateAsync(database, script, expiringKey, capacity: 1, refillRate: 2)).Allowed);
        var ttl = await database.KeyTimeToLiveAsync(expiringKey);
        Assert.IsTrue(ttl > TimeSpan.Zero && ttl <= TimeSpan.FromMilliseconds(500));
        using var expiryDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        expiryDeadline.CancelAfter(TimeSpan.FromSeconds(5));
        while (await database.KeyExistsAsync(expiringKey))
            await Task.Delay(TimeSpan.FromMilliseconds(25), expiryDeadline.Token);

        Assert.IsTrue((await EvaluateAsync(database, script, expiringKey, capacity: 1, refillRate: 2)).Allowed);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task ConcurrentRequests_ShareAllowanceAcrossIndependentLimiters()
    {
        var cancellationToken = context.CancellationToken;
        await using var redis = CreateRedisContainer();
        await redis.StartAsync(cancellationToken);

        var endpoint = $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}";
        using var firstConnection = await ConnectionMultiplexer.ConnectAsync(endpoint);
        using var secondConnection = await ConnectionMultiplexer.ConnectAsync(endpoint);
        var options = new RateLimitingOptions();
        options.Policies.Add("InventoryRead", new RateLimitPolicyOptions
        {
            Capacity = 5,
            RefillTokensPerSecond = 0.01,
            Scope = RateLimitScope.TenantUser,
            FailureMode = RateLimitFailureMode.FailClosed
        });
        var first = new RedisRateLimiter(firstConnection, new OptionsWrapper<RateLimitingOptions>(options),
            new RateLimitKeyBuilder("Test"));
        var second = new RedisRateLimiter(secondConnection, new OptionsWrapper<RateLimitingOptions>(options),
            new RateLimitKeyBuilder("Test"));
        var userId = Guid.NewGuid();
        var request = new RateLimitRequest("InventoryRead", new RateLimitSubject.TenantUser(42, userId));

        Assert.IsInstanceOfType<RateLimitResult.Allowed>(await first.TryAcquireAsync(request, cancellationToken));
        Assert.IsInstanceOfType<RateLimitResult.Allowed>(await second.TryAcquireAsync(request, cancellationToken));

        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(index =>
            (index % 2 == 0 ? first : second).TryAcquireAsync(request, cancellationToken)));

        Assert.HasCount(3, results.OfType<RateLimitResult.Allowed>().ToArray());
        Assert.HasCount(13, results.OfType<RateLimitResult.Rejected>().ToArray());
        var otherTenant = request with { Subject = new RateLimitSubject.TenantUser(43, userId) };
        Assert.IsInstanceOfType<RateLimitResult.Allowed>(await second.TryAcquireAsync(otherTenant, cancellationToken));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task HttpRequests_ShareBucketsOnlyWhenEndpointsSelectTheSamePolicy()
    {
        var cancellationToken = context.CancellationToken;
        await using var redis = CreateRedisContainer();
        await redis.StartAsync(cancellationToken);
        using var connection = await ConnectionMultiplexer.ConnectAsync(
            $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}");

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caching:Redis:Enabled"] = "true",
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:Policies:InventoryRead:Capacity"] = "1",
            ["RateLimiting:Policies:InventoryRead:RefillTokensPerSecond"] = "0.01",
            ["RateLimiting:Policies:InventoryRead:Scope"] = "TenantUser",
            ["RateLimiting:Policies:InventoryRead:FailureMode"] = "FailClosed",
            ["RateLimiting:Policies:InventoryExport:Capacity"] = "1",
            ["RateLimiting:Policies:InventoryExport:RefillTokensPerSecond"] = "0.01",
            ["RateLimiting:Policies:InventoryExport:Scope"] = "TenantUser",
            ["RateLimiting:Policies:InventoryExport:FailureMode"] = "FailClosed"
        });
        builder.Services.AddSingleton<IConnectionMultiplexer>(connection);
        builder.Services.AddRequestContexts();
        builder.Services.AddProblemDetails();
        builder.Services.AddRateLimitingInfrastructure(builder.Configuration);

        await using var app = builder.Build();
        var claims = new ClaimsIdentity(
            [new Claim("sub", Guid.NewGuid().ToString("D")), new Claim("tenantId", "42")],
            "IntegrationTest");
        app.UseRouting();
        app.Use(next => httpContext =>
        {
            httpContext.User = new ClaimsPrincipal(claims);
            return next(httpContext);
        });
        app.UseRequestContext();
        app.UseMiddleware<DistributedRateLimitingMiddleware>();
        app.MapGet("/inventory", () => Results.Ok()).WithMetadata(new RateLimitPolicyAttribute("InventoryRead"));
        app.MapGet("/inventory-summary", () => Results.Ok()).WithMetadata(new RateLimitPolicyAttribute("InventoryRead"));
        app.MapGet("/inventory-export", () => Results.Ok()).WithMetadata(new RateLimitPolicyAttribute("InventoryExport"));
        await app.StartAsync(cancellationToken);

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var first = await client.GetAsync("/inventory", cancellationToken);
        using var shared = await client.GetAsync("/inventory-summary", cancellationToken);
        using var isolated = await client.GetAsync("/inventory-export", cancellationToken);
        using var isolatedExhausted = await client.GetAsync("/inventory-export", cancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, shared.StatusCode);
        Assert.IsTrue(shared.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.AreEqual(HttpStatusCode.OK, isolated.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, isolatedExhausted.StatusCode);
        await app.StopAsync(cancellationToken);
    }

    private static IContainer CreateRedisContainer() => new ContainerBuilder("redis:8.2.11-alpine")
        .WithPortBinding(6379, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
        .Build();

    private static async Task<(bool Allowed, long RetryMs)> EvaluateAsync(
        IDatabase database, string script, string key, int capacity, double refillRate)
    {
        var result = (RedisResult[])(await database.ScriptEvaluateAsync(
            script, [key], [capacity, refillRate]))!;
        return ((long)result[0] == 1, (long)result[1]);
    }

    private static async Task<long> SeedBucketAsync(
        IDatabase database, string key, double tokens, int timeOffsetMs)
    {
        const string script = """
            local time = redis.call('TIME')
            local nowMs = tonumber(time[1]) * 1000 + math.floor(tonumber(time[2]) / 1000)
            local refillMs = nowMs + tonumber(ARGV[2])
            redis.call('HSET', KEYS[1], 'tokens', ARGV[1], 'lastRefillMs', string.format('%.0f', refillMs))
            return refillMs
            """;
        return (long)await database.ScriptEvaluateAsync(script, [key], [tokens, timeOffsetMs]);
    }
}
