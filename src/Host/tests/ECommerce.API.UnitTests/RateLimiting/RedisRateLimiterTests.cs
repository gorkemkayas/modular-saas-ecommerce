using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Infrastructure.RateLimiting;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;

namespace ECommerce.API.UnitTests.RateLimiting;

[TestClass]
public sealed class RedisRateLimiterTests
{
    [TestMethod]
    public async Task TryAcquireAsync_ReturnsUnavailableWithoutRetryWhenRedisReportsClusterDown()
    {
        var error = new RedisServerException(RedisErrorKind.ClusterDown, CommandFlags.None,
            "CLUSTERDOWN The cluster is down");
        var (limiter, database) = CreateLimiter(error);

        var result = await limiter.TryAcquireAsync(new RateLimitRequest("InventoryRead", new RateLimitSubject.Tenant(42)));

        Assert.IsInstanceOfType<RateLimitResult.Unavailable>(result);
        database.Verify(service => service.ScriptEvaluateAsync(
            It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(),
            CommandFlags.NoScriptCache | CommandFlags.CommandRetryNever), Times.Once);
    }

    [TestMethod]
    public async Task TryAcquireAsync_PropagatesUnexpectedScriptErrors()
    {
        var error = new RedisServerException(RedisErrorKind.UnknownError, CommandFlags.None,
            "ERR Invalid token bucket state");
        var (limiter, _) = CreateLimiter(error);

        var thrown = await Assert.ThrowsExactlyAsync<RedisServerException>(() =>
            limiter.TryAcquireAsync(new RateLimitRequest("InventoryRead", new RateLimitSubject.Tenant(42))));

        Assert.AreSame(error, thrown);
    }

    private static (RedisRateLimiter Limiter, Mock<IDatabase> Database) CreateLimiter(RedisServerException error)
    {
        var database = new Mock<IDatabase>(MockBehavior.Strict);
        database.Setup(service => service.ScriptEvaluateAsync(
                It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
            .ThrowsAsync(error);
        var connection = new Mock<IConnectionMultiplexer>();
        connection.Setup(service => service.GetDatabase(-1, null)).Returns(database.Object);
        var options = new RateLimitingOptions();
        options.Policies.Add("InventoryRead", new RateLimitPolicyOptions
        {
            Capacity = 20,
            RefillTokensPerSecond = 2,
            Scope = RateLimitScope.Tenant,
            FailureMode = RateLimitFailureMode.FailOpen
        });
        var limiter = new RedisRateLimiter(connection.Object, new OptionsWrapper<RateLimitingOptions>(options),
            new RateLimitKeyBuilder("Development"));
        return (limiter, database);
    }
}
