using System.Diagnostics;
using System.Net;
using BuildingBlocks.Application.Abstractions.Locking;
using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Infrastructure.Locking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

var password = Environment.GetEnvironmentVariable("REDIS_PASSWORD");
if (string.IsNullOrWhiteSpace(password))
    throw new InvalidOperationException("Set REDIS_PASSWORD for the isolated Redis test cluster.");

if (args is ["hold-until-killed", var tenant, var resource])
{
    await HoldUntilKilledAsync(password, "redis-7000:7000",
        CreateCrashKey(Guid.Parse(tenant), Guid.Parse(resource)), "00:00:06");
    return;
}

if (args is ["race-lock", var raceSeed, var raceTenant, var raceResource])
{
    await RaceForLockAsync(password, raceSeed, CreateRaceKey(Guid.Parse(raceTenant), Guid.Parse(raceResource)));
    return;
}

if (args is ["hold-failover", var ownerSeed, var ownerTenant, var ownerResource])
{
    await HoldUntilKilledAsync(password, ownerSeed,
        CreateFailoverKey(Guid.Parse(ownerTenant), Guid.Parse(ownerResource)), "00:01:00");
    return;
}

if (args is ["check-failover", var observerSeed, var observerTenant, var stableResource, var lostResource])
{
    var targetTenantId = Guid.Parse(observerTenant);
    await VerifyFailoverAcquisitionAsync(password, observerSeed,
        CreateFailoverKey(targetTenantId, Guid.Parse(stableResource)),
        CreateFailoverKey(targetTenantId, Guid.Parse(lostResource)));
    return;
}

using var providerA = CreateProvider("redis-7000:7000", password);
using var providerB = CreateProvider("redis-7001:7001", password);
var serviceA = providerA.GetRequiredService<IDistributedLockService>();
var serviceB = providerB.GetRequiredService<IDistributedLockService>();
var connectionA = providerA.GetRequiredService<IConnectionMultiplexer>();
var connectionB = providerB.GetRequiredService<IConnectionMultiplexer>();
var databaseA = connectionA.GetDatabase();
var databaseB = connectionB.GetDatabase();

Require(!ReferenceEquals(connectionA, connectionB) && !ReferenceEquals(serviceA, serviceB),
    "The clients must use separate connections and service providers.");
Require(ReferenceEquals(serviceA, providerA.GetRequiredService<IDistributedLockService>()),
    "The lock service must be a singleton within its service provider.");
await Task.WhenAll(WaitForClusterConnectionsAsync(connectionA), WaitForClusterConnectionsAsync(connectionB));

var tenantId = Guid.NewGuid();
var keysByPrimary = new Dictionary<EndPoint, DistributedLockKey>();
for (var index = 0; index < 100 && keysByPrimary.Count < 3; index++)
{
    var key = CreateKey("lifecycle");
    var endpoint = await databaseA.IdentifyEndpointAsync(key.Value, CommandFlags.DemandMaster)
        ?? throw new InvalidOperationException("Failed to identify the lock key's primary.");
    keysByPrimary.TryAdd(endpoint, key);
}
Require(keysByPrimary.Count == 3, "Expected lock keys mapped to three different primaries.");

foreach (var (primary, key) in keysByPrimary)
{
    var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var firstAttempt = AcquireAtSignalAsync(serviceA, key, start.Task);
    var secondAttempt = AcquireAtSignalAsync(serviceB, key, start.Task);
    start.SetResult();
    var handles = await Task.WhenAll(firstAttempt, secondAttempt);
    await using var first = handles[0];
    await using var second = handles[1];
    Require((first is null) != (second is null), "Expected exactly one concurrent winner.");

    var winner = first ?? second!;
    var contender = first is null ? serviceA : serviceB;
    var initialExpiration = await databaseB.KeyExpireTimeAsync(key.Value);
    Require(initialExpiration.HasValue, "The winning lock must have an expiry.");
    var initialToken = await databaseB.StringGetAsync(key.Value);
    Require(initialToken.HasValue, "The winning lock must have a token.");
    Require(await ((IManuallyRenewableDistributedLockHandle)winner).TryRenewAsync(), "The owner must be able to renew the lock.");
    Require(await databaseB.KeyExpireTimeAsync(key.Value) > initialExpiration,
        "Renewal must extend the expiry.");
    Require(await databaseB.StringGetAsync(key.Value) == initialToken,
        "Renewal must preserve the token.");

    await winner.DisposeAsync();
    Require(!await databaseB.KeyExistsAsync(key.Value), "Release must remove the lock key.");
    await using var next = await contender.TryAcquireAsync(key);
    Require(next is not null, "The other client must be able to acquire the released lock.");
    var nextToken = await databaseB.StringGetAsync(key.Value);
    Require(nextToken.HasValue && nextToken != initialToken, "Reacquisition must write a fresh token.");
    Console.WriteLine($"PASS {primary} slot {connectionA.GetHashSlot(key.Value)}: contention, TTL, renewal, release, reacquisition.");
}

var expiringKey = CreateKey("expiry");
await using var expiredHandle = await serviceA.TryAcquireAsync(expiringKey)
    ?? throw new InvalidOperationException("Initial acquisition for the expiry scenario failed.");

await WaitForExpirationAsync(databaseB, expiringKey);

await using var newOwner = await serviceB.TryAcquireAsync(expiringKey)
    ?? throw new InvalidOperationException("The second client could not acquire the expired lock.");
var newOwnerToken = await databaseB.StringGetAsync(expiringKey.Value);
var newOwnerExpiration = await databaseB.KeyExpireTimeAsync(expiringKey.Value);
Require(newOwnerToken.HasValue && newOwnerExpiration.HasValue,
    "The new owner must have a token and expiry.");
Require(!await ((IManuallyRenewableDistributedLockHandle)expiredHandle).TryRenewAsync() && expiredHandle.IsOwnershipLost,
    "Stale renewal must report ownership loss.");
await expiredHandle.DisposeAsync();
Require(await databaseB.StringGetAsync(expiringKey.Value) == newOwnerToken,
    "The expired handle changed the new owner's token.");
Require(await databaseB.KeyExpireTimeAsync(expiringKey.Value) == newOwnerExpiration,
    "The expired handle changed the new owner's expiry.");
Console.WriteLine("PASS expiry: stale renewal and release preserved the next owner's token and expiry.");

await VerifyAbandonedLeaseAsync(serviceB, databaseB);
await VerifyProcessContentionAsync(serviceB, databaseB);

var acquisitionTimeout = providerB.GetRequiredService<IOptions<DistributedLockOptions>>().Value.AcquisitionTimeout;
await AcquisitionChecks.VerifyContentionAsync(serviceA, serviceB, databaseB, acquisitionTimeout);

var delayedResponse = new DelayedRedisResponse<bool>(databaseA, nameof(IDatabaseAsync.StringSetAsync));
using (var delayedProvider = CreateProvider("redis-7000:7000", password,
    leaseDuration: "00:00:15", acquisitionTimeout: "00:00:01", connectionOverride: delayedResponse.Connection))
{
    await AcquisitionChecks.VerifyLateSuccessAsync(
        delayedProvider.GetRequiredService<IDistributedLockService>(), databaseB, delayedResponse);
}

var delayedRenewal = new DelayedRedisResponse<RedisResult>(databaseA, nameof(IDatabaseAsync.ScriptEvaluateAsync));
using (var delayedProvider = CreateProvider("redis-7000:7000", password,
    leaseDuration: "00:00:01", connectionOverride: delayedRenewal.Connection))
{
    await AcquisitionChecks.VerifyLateRenewalAsync(
        delayedProvider.GetRequiredService<IDistributedLockService>(), serviceB, databaseB, delayedRenewal);
}

DistributedLockKey CreateKey(string resource) =>
    DistributedLockKey.ForTenantResource("cluster-smoke", "catalog", tenantId, resource, Guid.NewGuid());

static async Task<IDistributedLockHandle?> AcquireAtSignalAsync(
    IDistributedLockService service, DistributedLockKey key, Task start)
{
    await start;
    return await service.TryAcquireAsync(key);
}

static async Task HoldUntilKilledAsync(string password, string seed, DistributedLockKey key, string leaseDuration)
{
    using var provider = CreateProvider(seed, password, leaseDuration);
    var service = provider.GetRequiredService<IDistributedLockService>();
    var handle = await service.TryAcquireAsync(key)
        ?? throw new InvalidOperationException("The child process could not acquire the lock.");

    Console.WriteLine("READY");
    await Task.Delay(Timeout.InfiniteTimeSpan);
    GC.KeepAlive(handle);
}

static async Task VerifyFailoverAcquisitionAsync(
    string password, string seed, DistributedLockKey stableKey, DistributedLockKey lostKey)
{
    using var provider = CreateProvider(seed, password);
    var service = provider.GetRequiredService<IDistributedLockService>();
    var database = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
    var stableToken = await database.StringGetAsync(stableKey.Value);
    Require(stableToken.HasValue, "The replicated lease is missing.");
    await using var blocked = await service.TryAcquireAsync(stableKey);
    Require(blocked is null && await database.StringGetAsync(stableKey.Value) == stableToken,
        "The competing client changed the replicated lease.");
    Console.WriteLine("PASS replicated lease: a competing client could not acquire the same key.");

    Require(!await database.KeyExistsAsync(lostKey.Value), "The unreplicated lease survived unexpectedly.");
    await using var acquired = await service.TryAcquireAsync(lostKey);
    Require(acquired is not null && await database.KeyTimeToLiveAsync(lostKey.Value) > TimeSpan.Zero,
        "The competing client could not acquire the lost lease.");
    Console.WriteLine("PASS lost lease: a competing client acquired the same key.");
}

static async Task VerifyAbandonedLeaseAsync(IDistributedLockService contender, IDatabase database)
{
    var tenantId = Guid.NewGuid();
    var resourceId = Guid.NewGuid();
    var key = CreateCrashKey(tenantId, resourceId);
    using var child = StartChild(false, "hold-until-killed", tenantId.ToString("D"), resourceId.ToString("D"));
    try
    {
        using var readyBudget = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Require(await child.StandardOutput.ReadLineAsync(readyBudget.Token) == "READY",
            "The child process did not confirm its acquisition.");

        var token = await database.StringGetAsync(key.Value);
        var expiration = await database.KeyExpireTimeAsync(key.Value);
        Require(token.HasValue && expiration.HasValue, "The child process must hold a lock with expiry.");

        await KillChildAsync(child);
        Require(child.ExitCode != 0, "Expected the child process to terminate abruptly.");

        Require(await database.StringGetAsync(key.Value) == token &&
                await database.KeyExpireTimeAsync(key.Value) == expiration,
            "The abandoned lock must retain its token and expiry after process termination.");

        await using var blocked = await contender.TryAcquireAsync(key);
        Require(blocked is null, "The contender acquired the lease before expiry.");
        Require(await database.KeyTimeToLiveAsync(key.Value) > TimeSpan.Zero,
            "The abandoned lock must still have a positive TTL after the blocked attempt.");

        await WaitForExpirationAsync(database, key);
        await using var acquired = await contender.TryAcquireAsync(key);
        Require(acquired is not null, "The contender could not acquire after the abandoned lease expired.");
        var newToken = await database.StringGetAsync(key.Value);
        Require(newToken.HasValue && newToken != token, "Reacquisition must write a fresh ownership token.");
        Console.WriteLine($"PASS process crash: child exited with code {child.ExitCode}; lease blocked acquisition until TTL expiry.");
    }
    finally
    {
        await KillChildAsync(child);
    }
}

static async Task RaceForLockAsync(string password, string seed, DistributedLockKey key)
{
    using var provider = CreateProvider(seed, password, leaseDuration: "00:00:15");
    var service = provider.GetRequiredService<IDistributedLockService>();
    var connection = provider.GetRequiredService<IConnectionMultiplexer>();
    await WaitForClusterConnectionsAsync(connection, report: false);

    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    Console.WriteLine("READY");
    Require(await Console.In.ReadLineAsync(budget.Token) == "START", "Expected the race start signal.");

    var handle = await service.TryAcquireAsync(key, budget.Token);
    if (handle is null)
    {
        Console.WriteLine("BUSY");
        return;
    }

    await using (handle)
    {
        Console.WriteLine("ACQUIRED");
        Require(await Console.In.ReadLineAsync(budget.Token) == "RELEASE", "Expected the release signal.");
    }
    Console.WriteLine("RELEASED");
}

static async Task VerifyProcessContentionAsync(IDistributedLockService observer, IDatabase database)
{
    var tenantId = Guid.NewGuid();
    var resourceId = Guid.NewGuid();
    var key = CreateRaceKey(tenantId, resourceId);
    using var first = StartChild(true, "race-lock", "redis-7000:7000", tenantId.ToString("D"), resourceId.ToString("D"));
    Process? second = null;
    try
    {
        second = StartChild(true, "race-lock", "redis-7001:7001", tenantId.ToString("D"), resourceId.ToString("D"));
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ready = await ReadBothAsync(first, second, budget.Token);
        Require(ready.All(result => result == "READY"), "Both lock clients must be ready before starting the race.");

        await Task.WhenAll(SendAsync(first, "START", budget.Token), SendAsync(second, "START", budget.Token));
        var outcomes = await ReadBothAsync(first, second, budget.Token);
        Require(outcomes.Count(result => result == "ACQUIRED") == 1 &&
                outcomes.Count(result => result == "BUSY") == 1,
            $"Expected one winner and one busy client. Results: {string.Join(", ", outcomes)}.");

        var winner = outcomes[0] == "ACQUIRED" ? first : second;
        var loser = outcomes[0] == "ACQUIRED" ? second : first;
        await loser.WaitForExitAsync(budget.Token);
        Require(loser.ExitCode == 0 && !winner.HasExited, "The winner must hold its lease until the other client finishes.");
        Require(await database.KeyTimeToLiveAsync(key.Value) > TimeSpan.Zero,
            "The winning process must still hold an unexpired lease.");

        await SendAsync(winner, "RELEASE", budget.Token);
        Require(await winner.StandardOutput.ReadLineAsync(budget.Token) == "RELEASED",
            "The winning process did not confirm release.");
        await winner.WaitForExitAsync(budget.Token);
        Require(winner.ExitCode == 0 && !await database.KeyExistsAsync(key.Value),
            "The winning process did not release the key.");

        await using var acquired = await observer.TryAcquireAsync(key, budget.Token);
        Require(acquired is not null, "The key could not be acquired after the winning process released it.");
        Console.WriteLine($"PASS process contention: PID {winner.Id} acquired, PID {loser.Id} was busy, and release made the key available.");
    }
    finally
    {
        try
        {
            await KillChildAsync(first);
        }
        finally
        {
            if (second is not null)
            {
                using (second)
                    await KillChildAsync(second);
            }
        }
    }
}

static Process StartChild(bool redirectInput, params string[] arguments)
{
    var startInfo = new ProcessStartInfo("dotnet")
    {
        UseShellExecute = false,
        RedirectStandardInput = redirectInput,
        RedirectStandardOutput = true
    };
    startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
    foreach (var argument in arguments)
        startInfo.ArgumentList.Add(argument);

    return Process.Start(startInfo)
        ?? throw new InvalidOperationException("Could not start a lock client process.");
}

static Task<string?[]> ReadBothAsync(Process first, Process second, CancellationToken cancellationToken) =>
    Task.WhenAll(first.StandardOutput.ReadLineAsync(cancellationToken).AsTask(),
        second.StandardOutput.ReadLineAsync(cancellationToken).AsTask());

static async Task SendAsync(Process child, string command, CancellationToken cancellationToken)
{
    await child.StandardInput.WriteLineAsync(command.AsMemory(), cancellationToken);
    await child.StandardInput.FlushAsync(cancellationToken);
}

static async Task KillChildAsync(Process child)
{
    if (!child.HasExited)
        child.Kill();

    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
}

static DistributedLockKey CreateCrashKey(Guid tenantId, Guid resourceId) =>
    DistributedLockKey.ForTenantResource("cluster-smoke", "catalog", tenantId, "process-crash", resourceId);

static DistributedLockKey CreateRaceKey(Guid tenantId, Guid resourceId) =>
    DistributedLockKey.ForTenantResource("cluster-smoke", "catalog", tenantId, "process-race", resourceId);

static DistributedLockKey CreateFailoverKey(Guid tenantId, Guid resourceId) =>
    DistributedLockKey.ForTenantResource("cluster-smoke", "catalog", tenantId, "failover", resourceId);

static async Task WaitForExpirationAsync(IDatabase database, DistributedLockKey key)
{
    using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(8));
    while (await database.KeyExistsAsync(key.Value).WaitAsync(wait.Token))
        await Task.Delay(TimeSpan.FromMilliseconds(25), wait.Token);
}

static async Task WaitForClusterConnectionsAsync(IConnectionMultiplexer connection, bool report = true)
{
    using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    while (true)
    {
        var connectedPrimaries = connection.GetEndPoints()
            .Select(endpoint => connection.GetServer(endpoint))
            .Count(server => server.IsConnected && !server.IsReplica);
        if (connectedPrimaries >= 3)
        {
            if (report)
                Console.WriteLine($"PASS client discovery: {connectedPrimaries} connected Cluster primaries.");
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), wait.Token);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException($"Expected three connected Cluster primaries, found {connectedPrimaries}.");
        }
    }
}

static ServiceProvider CreateProvider(
    string seed,
    string password,
    string leaseDuration = "00:00:03",
    string acquisitionTimeout = "00:00:00.450",
    IConnectionMultiplexer? connectionOverride = null)
{
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Caching:Redis:Enabled"] = "true",
        ["Caching:Redis:Endpoints:0"] = seed,
        ["Caching:Redis:Password"] = password,
        ["DistributedLocking:LeaseDuration"] = leaseDuration,
        ["DistributedLocking:AcquisitionTimeout"] = acquisitionTimeout
    }).Build();

    var services = new ServiceCollection();
    services.AddLogging();
    services.AddCachingInfrastructure(configuration);
    services.AddDistributedLockingOptions(configuration);
    if (connectionOverride is not null)
        services.Replace(ServiceDescriptor.Singleton<IConnectionMultiplexer>(connectionOverride));
    return services.BuildServiceProvider();
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
