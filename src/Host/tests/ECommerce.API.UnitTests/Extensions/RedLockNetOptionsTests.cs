using BuildingBlocks.Infrastructure.Locking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.API.UnitTests.Extensions;

[TestClass]
public sealed class RedLockNetOptionsTests
{
    [TestMethod]
    public void Provider_DefaultsToCluster()
    {
        Assert.AreEqual("RedisCluster", new DistributedLockOptions().Provider);
    }

    [TestMethod]
    [DataRow("DistributedLocking:Provider", "Unknown")]
    [DataRow("Caching:Redis:Enabled", "false")]
    [DataRow("Caching:Redis:Endpoints:0", "REDLOCK-1:6379")]
    [DataRow("DistributedLocking:LeaseDuration", "00:00:00.009")]
    [DataRow("DistributedLocking:RedLockNet:Password", "")]
    [DataRow("DistributedLocking:RedLockNet:TimeoutMilliseconds", "0")]
    [DataRow("DistributedLocking:RedLockNet:Endpoints:4", "REDLOCK-1:6379")]
    [DataRow("DistributedLocking:RedLockNet:Endpoints:4", "redlock-5:99999")]
    [DataRow("DistributedLocking:RedLockNet:Endpoints:4", "redlock-5:6379,ssl=true")]
    [DataRow("DistributedLocking:RedLockNet:Endpoints:5", "redlock-6:6379")]
    public void RedLockNet_RejectsInvalidConfiguration(string setting, string value)
    {
        var values = new Dictionary<string, string?>
        {
            ["Caching:Redis:Enabled"] = "true",
            ["DistributedLocking:Provider"] = "RedLockNet",
            ["DistributedLocking:RedLockNet:Password"] = Guid.NewGuid().ToString()
        };
        for (var i = 0; i < 5; i++)
            values[$"DistributedLocking:RedLockNet:Endpoints:{i}"] = $"redlock-{i + 1}:6379";
        values[setting] = value;

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddDistributedLockingOptions(configuration);
        using var provider = services.BuildServiceProvider();
        Assert.ThrowsExactly<OptionsValidationException>(
            () => _ = provider.GetRequiredService<IOptions<DistributedLockOptions>>().Value);
    }
}
