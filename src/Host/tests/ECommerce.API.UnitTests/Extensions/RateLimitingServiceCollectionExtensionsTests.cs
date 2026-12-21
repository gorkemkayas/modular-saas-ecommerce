using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Infrastructure.RateLimiting;
using ECommerce.API.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;

namespace ECommerce.API.UnitTests.Extensions;

[TestClass]
public sealed class RateLimitingServiceCollectionExtensionsTests
{
    private const string InventoryReadPath = "RateLimiting:Policies:InventoryRead";

    [TestMethod]
    public async Task StartAsync_StartsWithRateLimitingDisabledWhenSectionIsMissing()
    {
        using var host = BuildHost(new Dictionary<string, string?>(), useInfrastructure: true);

        await host.StartAsync();

        var options = host.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        Assert.IsFalse(options.Enabled);
        Assert.HasCount(0, options.Policies);
        Assert.IsNull(host.Services.GetService<IRateLimiter>());
        await host.StopAsync();
    }

    [TestMethod]
    public async Task StartAsync_StartsAndBindsValidPolicy()
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            [$"{InventoryReadPath}:Capacity"] = "10",
            [$"{InventoryReadPath}:RefillTokensPerSecond"] = "0.1",
            [$"{InventoryReadPath}:Scope"] = "TenantUser",
            [$"{InventoryReadPath}:FailureMode"] = "FailClosed"
        });

        await host.StartAsync();

        var options = host.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        Assert.IsTrue(options.Enabled);
        var policy = options.Policies["InventoryRead"];
        Assert.AreEqual(10, policy.Capacity);
        Assert.AreEqual(0.1, policy.RefillTokensPerSecond);
        Assert.AreEqual<RateLimitScope?>(RateLimitScope.TenantUser, policy.Scope);
        Assert.AreEqual<RateLimitFailureMode?>(RateLimitFailureMode.FailClosed, policy.FailureMode);
        await host.StopAsync();
    }

    [TestMethod]
    public async Task StartAsync_RejectsEnabledRateLimitingWithoutPolicies()
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true"
        });

        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => host.StartAsync());

        Assert.HasCount(1, exception.Failures);
        Assert.IsTrue(exception.Failures.Single().StartsWith("RateLimiting:Policies ", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task StartAsync_ReportsAllInvalidPolicyFields()
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            [$"{InventoryReadPath}:Capacity"] = "0",
            [$"{InventoryReadPath}:RefillTokensPerSecond"] = "0",
            [$"{InventoryReadPath}:Scope"] = "TenantUser"
        });

        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => host.StartAsync());

        var failures = exception.Failures.ToArray();
        Assert.HasCount(3, failures);
        foreach (var field in new[] { "Capacity", "RefillTokensPerSecond", "FailureMode" })
        {
            var path = $"{InventoryReadPath}:{field}";
            Assert.IsTrue(failures.Any(failure => failure.StartsWith($"{path} ", StringComparison.Ordinal)),
                $"Expected validation failure for {path}.");
        }
    }

    [TestMethod]
    [DataRow("1e-20", false)]
    [DataRow("1e-11", false)]
    [DataRow("1.1e-11", true)]
    public async Task StartAsync_RequiresFullRefillDurationWithinSupportedRange(string refillRate, bool shouldStart)
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            [$"{InventoryReadPath}:Capacity"] = "10",
            [$"{InventoryReadPath}:RefillTokensPerSecond"] = refillRate,
            [$"{InventoryReadPath}:Scope"] = "TenantUser",
            [$"{InventoryReadPath}:FailureMode"] = "FailClosed"
        });

        if (shouldStart)
        {
            await host.StartAsync();
            await host.StopAsync();
            return;
        }

        var error = await Assert.ThrowsExactlyAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.HasCount(1, error.Failures);
        Assert.IsTrue(error.Failures.Single().StartsWith(
            $"{InventoryReadPath}:RefillTokensPerSecond is too low", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task StartAsync_RejectsEnabledRateLimitingWhenRedisIsDisabled()
    {
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            [$"{InventoryReadPath}:Capacity"] = "10",
            [$"{InventoryReadPath}:RefillTokensPerSecond"] = "0.1",
            [$"{InventoryReadPath}:Scope"] = "TenantUser",
            [$"{InventoryReadPath}:FailureMode"] = "FailClosed"
        }, useInfrastructure: true);

        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.HasCount(1, exception.Failures);
        Assert.Contains("Caching:Redis:Enabled", exception.Failures.Single());
    }

    [TestMethod]
    public async Task StartAsync_RegistersSingletonLimiterWithExistingRedisConnection()
    {
        var connection = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        using var host = BuildHost(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            ["Caching:Redis:Enabled"] = "true",
            [$"{InventoryReadPath}:Capacity"] = "10",
            [$"{InventoryReadPath}:RefillTokensPerSecond"] = "0.1",
            [$"{InventoryReadPath}:Scope"] = "TenantUser",
            [$"{InventoryReadPath}:FailureMode"] = "FailClosed"
        }, useInfrastructure: true, connection: connection.Object);

        await host.StartAsync();

        var limiter = host.Services.GetRequiredService<IRateLimiter>();
        Assert.IsInstanceOfType<RedisRateLimiter>(limiter);
        Assert.AreSame(limiter, host.Services.GetRequiredService<IRateLimiter>());
        Assert.AreSame(connection.Object, host.Services.GetRequiredService<IConnectionMultiplexer>());
        connection.VerifyNoOtherCalls();
        await host.StopAsync();
    }

    [TestMethod]
    [DataRow("Ip", true)]
    [DataRow("TenantUser", false)]
    public async Task StartAsync_ValidatesApiPolicyScopesAgainstTheShippedConfiguration(
        string publicScope, bool shouldStart)
    {
        var builder = new HostApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"));
        builder.Configuration["RateLimiting:Enabled"] = "true";
        builder.Configuration[$"RateLimiting:Policies:{ApiRateLimitPolicies.PublicApi}:Scope"] = publicScope;
        builder.Services.AddRateLimitingOptions(builder.Configuration);
        builder.Services.AddApiRateLimitPolicyValidation();
        using var host = builder.Build();

        if (shouldStart)
        {
            await host.StartAsync();
            await host.StopAsync();
            return;
        }

        var error = await Assert.ThrowsExactlyAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Contains($"RateLimiting:Policies:{ApiRateLimitPolicies.PublicApi}", error.Failures.Single());
    }

    private static IHost BuildHost(
        Dictionary<string, string?> settings,
        bool useInfrastructure = false,
        IConnectionMultiplexer? connection = null)
    {
        var builder = new HostApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true });

        builder.Configuration.AddInMemoryCollection(settings);
        if (connection is not null)
            builder.Services.AddSingleton(connection);

        if (useInfrastructure)
            builder.Services.AddRateLimitingInfrastructure(builder.Configuration);
        else
            builder.Services.AddRateLimitingOptions(builder.Configuration);

        return builder.Build();
    }
}
