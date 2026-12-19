using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Locking;
using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Infrastructure.Locking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

var available = int.Parse(args.Single());
var password = Environment.GetEnvironmentVariable("REDLOCK_PASSWORD")
    ?? throw new InvalidOperationException("Run through verify.sh on an isolated network.");
var endpoints = Enumerable.Range(1, 5).Select(i => $"redlock-{i}:6379").ToArray();
var storeId = Guid.NewGuid();
var key = DistributedLockKey.ForTenantResource("probe", "catalog", Guid.NewGuid(), "store", storeId);
var redisKey = $"redlock:{key.Value}";

await using var first = CreateProvider();
await using var second = CreateProvider();
var owner = first.GetRequiredService<IDistributedLockService>();
var contender = second.GetRequiredService<IDistributedLockService>();
var observers = await Task.WhenAll(endpoints.Take(available).Select(endpoint =>
    ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions
    {
        EndPoints = { endpoint }, Password = password, AllowAdmin = true
    })));
var databases = observers.Select(connection => connection.GetDatabase()).ToArray();
try
{
    if (available < 5)
    {
        await using var handle = await owner.TryAcquireAsync(key);
        Require((handle is not null) == (available >= 3), "Unexpected quorum outcome.");
        foreach (var database in databases)
            Require(await database.KeyExistsAsync(redisKey) == (available >= 3), "Unexpected partial lease.");
        Console.WriteLine($"PASS {available}/5 participants, acquisition and partial cleanup");
        return;
    }

    await VerifyContentionAsync();
    await VerifyLossAsync();
    await VerifyDelayedWriteAsync();
    await VerifyCancellationDuringWriteAsync();
}
finally
{
    foreach (var observer in observers)
        await observer.DisposeAsync();
}

async Task VerifyContentionAsync()
{
    var results = await Task.WhenAll(owner.TryAcquireAsync(key), contender.TryAcquireAsync(key));
    await using var winner = results.Single(result => result is not null)!;
    Require(winner is not IManuallyRenewableDistributedLockHandle, "Unexpected manual renewal.");
    var other = results[0] is null ? owner : contender;
    var otherTenant = DistributedLockKey.ForTenantResource("probe", "catalog", Guid.NewGuid(), "store", storeId);
    await using var isolated = await other.TryAcquireAsync(otherTenant);
    Require(isolated is not null, "Different tenants must not contend.");

    using var cancellation = new CancellationTokenSource(100);
    try
    {
        await using var unexpected = await other.TryAcquireAsync(key, cancellation.Token);
        throw new InvalidOperationException("Cancellation did not propagate.");
    }
    catch (OperationCanceledException exception) when (exception.CancellationToken == cancellation.Token)
    {
    }

    var token = await databases[0].StringGetAsync(redisKey);
    Require(token.HasValue, "Expected a token.");
    await Task.Delay(3400);
    foreach (var database in databases)
        Require(await database.StringGetAsync(redisKey) == token, "Token changed across renewal.");
    Require(!winner.IsOwnershipLost, "Healthy lease lost.");
    await winner.DisposeAsync();
    await using var replacement = await other.TryAcquireAsync(key);
    Require(replacement is not null, "Release did not allow reacquisition.");
    Console.WriteLine("PASS contention, tenant isolation, cancellation, automatic renewal and release");
}

async Task VerifyLossAsync()
{
    await using var stale = await owner.TryAcquireAsync(key)
        ?? throw new InvalidOperationException("Missing initial handle.");
    var replacement = Guid.NewGuid().ToString("N");
    foreach (var database in databases.Take(3))
        await database.StringSetAsync(redisKey, replacement, TimeSpan.FromSeconds(20));

    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    while (!stale.IsOwnershipLost)
        await Task.Delay(50, deadline.Token);
    // Leave the handle open to check that the adapter itself stops automatic extension.
    foreach (var database in databases.Take(3))
    {
        Require(await database.StringGetAsync(redisKey) == replacement &&
                await database.KeyTimeToLiveAsync(redisKey) > TimeSpan.FromSeconds(10),
            "Stale renewal or disposal modified the replacement.");
        await database.KeyDeleteAsync(redisKey);
    }

    await Task.Delay(1800);
    Require(stale.IsOwnershipLost, "Observed loss was cleared.");
    foreach (var database in databases)
        Require(!await database.KeyExistsAsync(redisKey), "Lost lease was recreated.");
    Console.WriteLine("PASS renewal quorum loss, stale owner safety and terminal loss");
}

async Task VerifyDelayedWriteAsync()
{
    await Task.WhenAll(databases.Select(db => db.ExecuteAsync("CLIENT", "PAUSE", 1500, "WRITE")));
    var elapsed = Stopwatch.StartNew();
    await using var late = await owner.TryAcquireAsync(key);
    Require(late is null && elapsed.ElapsedMilliseconds is >= 700 and < 1400, "Acquisition exceeded budget.");
    await Task.Delay(1250);
    foreach (var database in databases)
        Require(!await database.KeyExistsAsync(redisKey), "Late acquisition was not cleaned up.");
    Console.WriteLine("PASS acquisition timeout and cleanup before lease expiry");
}

async Task VerifyCancellationDuringWriteAsync()
{
    await Task.WhenAll(databases.Select(db => db.ExecuteAsync("CLIENT", "PAUSE", 1000, "WRITE")));
    using var cancellation = new CancellationTokenSource(150);
    try
    {
        await using var unexpected = await owner.TryAcquireAsync(key, cancellation.Token);
        throw new InvalidOperationException("In-flight cancellation did not propagate.");
    }
    catch (OperationCanceledException exception) when (exception.CancellationToken == cancellation.Token)
    {
    }

    await Task.Delay(1500);
    foreach (var database in databases)
        Require(!await database.KeyExistsAsync(redisKey), "Cancelled acquisition was not cleaned up.");
    Console.WriteLine("PASS cancellation during delayed write and cleanup before lease expiry");
}

ServiceProvider CreateProvider()
{
    var values = new Dictionary<string, string?>
    {
        ["Caching:Redis:Enabled"] = "true",
        ["DistributedLocking:Provider"] = "RedLockNet",
        ["DistributedLocking:LeaseDuration"] = "00:00:03",
        ["DistributedLocking:AcquisitionTimeout"] = available == 5 ? "00:00:00.800" : "00:00:04",
        ["DistributedLocking:RedLockNet:TimeoutMilliseconds"] = available == 5 ? "2500" : "500",
        ["DistributedLocking:RedLockNet:Password"] = password
    };
    for (var i = 0; i < endpoints.Length; i++)
        values[$"DistributedLocking:RedLockNet:Endpoints:{i}"] = endpoints[i];

    var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddCachingInfrastructure(configuration);
    services.AddDistributedLockingOptions(configuration);
    return services.BuildServiceProvider();
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
