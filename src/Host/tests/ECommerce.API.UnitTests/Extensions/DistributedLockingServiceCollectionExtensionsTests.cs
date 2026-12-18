using BuildingBlocks.Infrastructure.Locking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ECommerce.API.UnitTests.Extensions;

[TestClass]
public sealed class DistributedLockingServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddDistributedLockingOptions_BindsConfiguredDurations()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DistributedLocking:LeaseDuration"] = "00:00:45",
                ["DistributedLocking:AcquisitionTimeout"] = "00:00:03",
                ["DistributedLocking:InitialRetryDelay"] = "00:00:00.050",
                ["DistributedLocking:MaxRetryDelay"] = "00:00:00.300"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddDistributedLockingOptions(configuration);

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<DistributedLockOptions>>().Value;

        Assert.AreEqual(TimeSpan.FromSeconds(45), options.LeaseDuration);
        Assert.AreEqual(TimeSpan.FromSeconds(3), options.AcquisitionTimeout);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), options.InitialRetryDelay);
        Assert.AreEqual(TimeSpan.FromMilliseconds(300), options.MaxRetryDelay);
    }

    [TestMethod]
    [DataRow("LeaseDuration", "00:00:00.0005")]
    [DataRow("AcquisitionTimeout", "00:00:00")]
    [DataRow("InitialRetryDelay", "-00:00:00.001")]
    [DataRow("MaxRetryDelay", "00:00:00.024")]
    public async Task StartAsync_RejectsInvalidDuration(string setting, string value)
    {
        var builder = new HostApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true });

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"DistributedLocking:{setting}"] = value
        });
        builder.Services.AddDistributedLockingOptions(builder.Configuration);

        using var host = builder.Build();

        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => host.StartAsync());

        Assert.IsTrue(exception.Failures.Any(failure =>
            failure.StartsWith($"DistributedLocking:{setting} ", StringComparison.Ordinal)));
    }
}
