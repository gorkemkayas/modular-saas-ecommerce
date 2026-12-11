using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class RedisHealthCheck(
    IConnectionMultiplexer connection,
    IOptions<RedisOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await connection.GetDatabase()
                .PingAsync()
                .WaitAsync(options.Value.OperationTimeout, cancellationToken);

            return HealthCheckResult.Healthy();
        }
        catch (TimeoutException)
        {
            return HealthCheckResult.Degraded("Redis did not respond in time.");
        }
        catch (RedisException)
        {
            return HealthCheckResult.Degraded("Redis connectivity check failed.");
        }
    }
}