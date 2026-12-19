using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Infrastructure.Locking;

public static class DistributedLockingServiceCollectionExtensions
{
    public static IServiceCollection AddDistributedLockingOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DistributedLockOptions>()
            .Bind(configuration.GetSection(DistributedLockOptions.SectionName))
            .Validate(options => options.Provider is "RedisCluster" or "RedLockNet",
                "DistributedLocking:Provider must be RedisCluster or RedLockNet.")
            .Validate(options => options.Provider != "RedLockNet" ||
                configuration.GetValue<bool>("Caching:Redis:Enabled") &&
                options.RedLockNet.HasIndependentEndpoints(
                    configuration.GetSection("Caching:Redis:Endpoints").Get<string[]>() ?? []) &&
                !string.IsNullOrWhiteSpace(options.RedLockNet.Password) &&
                options.RedLockNet.TimeoutMilliseconds is >= 1 and <= 60000 &&
                options.LeaseDuration.TotalMilliseconds is >= 10 and <= int.MaxValue,
                "DistributedLocking:RedLockNet requires enabled Redis caching, five distinct non-cache host:port endpoints, a password, a 1–60000 ms timeout and a 10–2147483647 ms lease.")
            .Validate(
                options => options.LeaseDuration >= TimeSpan.FromMilliseconds(1) &&
                           options.LeaseDuration < TimeSpan.MaxValue,
                "DistributedLocking:LeaseDuration must be at least 1 millisecond and less than TimeSpan.MaxValue.")
            .Validate(
                options => options.AcquisitionTimeout >= TimeSpan.FromMilliseconds(1) &&
                           options.AcquisitionTimeout <= TimeSpan.FromMilliseconds(uint.MaxValue - 1L),
                "DistributedLocking:AcquisitionTimeout must be between 1 and 4294967294 milliseconds.")
            .Validate(
                options => options.InitialRetryDelay >= TimeSpan.FromMilliseconds(1),
                "DistributedLocking:InitialRetryDelay must be at least 1 millisecond.")
            .Validate(
                options => options.MaxRetryDelay >= options.InitialRetryDelay,
                "DistributedLocking:MaxRetryDelay must be greater than or equal to InitialRetryDelay.")
            .ValidateOnStart();

        return services;
    }
}