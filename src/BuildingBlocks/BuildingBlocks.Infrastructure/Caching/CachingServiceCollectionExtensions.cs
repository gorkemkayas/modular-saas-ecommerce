using BuildingBlocks.Application.Abstractions.Caching;
using BuildingBlocks.Application.Abstractions.Locking;
using BuildingBlocks.Infrastructure.Locking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.Infrastructure.Caching;

public static class CachingServiceCollectionExtensions
{
    public static IServiceCollection AddCachingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? backplaneEnvironmentName = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CacheJitterOptions>()
            .Bind(configuration.GetSection(CacheJitterOptions.SectionName))
            .Validate(options => options.JitterPercentage is >= 0 and <= 20,
                "Caching:JitterPercentage must be between 0 and 20.")
            .ValidateOnStart();

        services.AddOptions<RedisOptions>()
            .Bind(configuration.GetSection(RedisOptions.SectionName))
            .Validate(
                options => !options.Enabled ||
                    options.Endpoints is { Length: > 0 } &&
                    options.Endpoints.All(endpoint => !string.IsNullOrWhiteSpace(endpoint)),
                "At least one Redis endpoint is required when caching is enabled.")
            .Validate(
                options => !options.Enabled || !string.IsNullOrWhiteSpace(options.Password),
                "A Redis password is required when caching is enabled.")
            .Validate(
                options => options.ConnectTimeout > TimeSpan.Zero &&
                    options.ConnectTimeout <= TimeSpan.FromMinutes(1),
                "Redis connection timeout must be between 0 and 1 minute.")
            .Validate(
                options => options.OperationTimeout > TimeSpan.Zero &&
                    options.OperationTimeout <= TimeSpan.FromMinutes(1),
                "Redis operation timeout must be between 0 and 1 minute.")
            .Validate(
                options => options.ConnectRetry is >= 0 and <= 10,
                "Redis connection retry count must be between 0 and 10.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ClientName),
                "Redis client name is required.")
            .ValidateOnStart();

        var healthChecks = services.AddHealthChecks();

        services.AddHybridCache();
        services.AddSingleton<HybridCacheService>();
        services.AddSingleton<ICacheService>(sp => sp.GetRequiredService<HybridCacheService>());
        services.AddSingleton<IDistributedCacheInvalidator>(sp => sp.GetRequiredService<HybridCacheService>());

        if (!configuration.GetValue<bool>($"{RedisOptions.SectionName}:Enabled"))
            return services;
        
        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var options = sp.
                GetRequiredService<IOptions<RedisOptions>>()
                .Value;

            var redisConfiguration = ConfigurationOptions.Parse(
                string.Join(",", options.Endpoints));
            
            redisConfiguration.Password = options.Password;
            redisConfiguration.Ssl = options.Ssl;
            redisConfiguration.ClientName = options.ClientName;

            redisConfiguration.ConnectTimeout = checked((int)options.ConnectTimeout.TotalMilliseconds);
            redisConfiguration.SyncTimeout = checked((int)options.OperationTimeout.TotalMilliseconds);
            redisConfiguration.AsyncTimeout = checked((int)options.OperationTimeout.TotalMilliseconds);

            redisConfiguration.ConnectRetry = options.ConnectRetry;
            redisConfiguration.AbortOnConnectFail = options.AbortOnConnectFail;
            redisConfiguration.DefaultDatabase = 0;

            return ConnectionMultiplexer.Connect(redisConfiguration);

        });

        if (configuration[$"{DistributedLockOptions.SectionName}:Provider"] == "RedLockNet")
            services.AddSingleton<IDistributedLockService, RedLockNetDistributedLockService>();
        else
            services.AddSingleton<IDistributedLockService, RedisDistributedLockService>();

        if (backplaneEnvironmentName is not null)
        {
            services.AddSingleton(new CacheBackplaneContext(backplaneEnvironmentName));
            services.AddSingleton<ICacheBackplane, RedisCacheBackplane>();
            services.AddHostedService<RedisCacheBackplaneSubscriber>();
        }

        services.AddStackExchangeRedisCache(_ => {});

        services.AddOptions<RedisCacheOptions>()
            .Configure<IConnectionMultiplexer>((cacheOptions, multiplexer) =>
            {
                cacheOptions.ConnectionMultiplexerFactory =
                    () => Task.FromResult(multiplexer);
            });
        
        healthChecks.AddCheck<RedisHealthCheck>(
            name: "redis",
            failureStatus: HealthStatus.Degraded,
            tags: ["redis"]);

        return services;
    }
}
