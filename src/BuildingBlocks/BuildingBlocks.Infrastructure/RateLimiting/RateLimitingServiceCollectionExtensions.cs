using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.RateLimiting;

public static class RateLimitingServiceCollectionExtensions
{
    public static IServiceCollection AddRateLimitingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddRateLimitingOptions(configuration);

        const string redisEnabledPath = $"{RedisOptions.SectionName}:{nameof(RedisOptions.Enabled)}";
        var redisEnabled = configuration.GetValue<bool>(redisEnabledPath);
        services.AddOptions<RateLimitingOptions>().Validate(
            options => !options.Enabled || redisEnabled,
            $"RateLimiting:Enabled requires {redisEnabledPath} to be true.");

        if (!configuration.GetValue<bool>($"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.Enabled)}") ||
            !redisEnabled)
        {
            return services;
        }

        services.AddSingleton(provider => new RateLimitKeyBuilder(
            provider.GetRequiredService<IHostEnvironment>().EnvironmentName));
        services.AddSingleton<IRateLimiter, RedisRateLimiter>();

        return services;
    }

    public static IServiceCollection AddRateLimitingOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();

        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateOnStart();

        return services;
    }
}
