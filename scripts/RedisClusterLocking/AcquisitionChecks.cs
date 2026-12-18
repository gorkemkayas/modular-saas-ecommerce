using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Locking;
using StackExchange.Redis;

internal static class AcquisitionChecks
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(4);

    internal static async Task VerifyContentionAsync(
        IDistributedLockService owner,
        IDistributedLockService contender,
        IDatabase database,
        TimeSpan acquisitionTimeout)
    {
        var retryKey = CreateKey("retry");
        await using (var held = await AcquireAsync(owner, retryKey))
        {
            var pending = contender.TryAcquireAsync(retryKey);
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            Require(!pending.IsCompleted, "Retry did not wait for the held lease.");

            await held.DisposeAsync();
            await using var acquired = await pending.WaitAsync(TestTimeout);
            Require(acquired is not null, "The waiting client did not acquire the released lease.");
        }
        Console.WriteLine("PASS acquisition retry: waiting client acquired the released key.");

        var timeoutKey = CreateKey("timeout");
        await using (var held = await AcquireAsync(owner, timeoutKey))
        {
            var token = await database.StringGetAsync(timeoutKey.Value);
            var stopwatch = Stopwatch.StartNew();
            await using var timedOut = await contender.TryAcquireAsync(timeoutKey).WaitAsync(TestTimeout);
            var elapsed = stopwatch.Elapsed;

            Require(timedOut is null && elapsed >= acquisitionTimeout - TimeSpan.FromMilliseconds(25),
                "The busy lease did not return null near the acquisition deadline.");
            Require(token.HasValue && await database.StringGetAsync(timeoutKey.Value) == token,
                "The timed-out attempt changed the owner's token.");
            Console.WriteLine($"PASS acquisition timeout: null after {elapsed.TotalMilliseconds:F0} ms for a {acquisitionTimeout.TotalMilliseconds:F0} ms budget.");
        }

        var cancellationKey = CreateKey("cancellation");
        await using (var held = await AcquireAsync(owner, cancellationKey))
        using (var caller = new CancellationTokenSource())
        {
            var token = await database.StringGetAsync(cancellationKey.Value);
            var pending = contender.TryAcquireAsync(cancellationKey, caller.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(75));
            Require(!pending.IsCompleted, "Acquisition stopped before the caller requested cancellation.");
            caller.Cancel();

            try
            {
                await using var unexpected = await pending.WaitAsync(TestTimeout);
                throw new InvalidOperationException("Expected the pending acquisition to be canceled.");
            }
            catch (OperationCanceledException exception) when (exception.CancellationToken == caller.Token)
            {
                Require(token.HasValue && await database.StringGetAsync(cancellationKey.Value) == token,
                    "The canceled attempt changed the owner's token.");
            }
        }
        Console.WriteLine("PASS acquisition cancellation: the waiting caller received its own cancellation token.");
    }

    internal static async Task VerifyLateSuccessAsync(
        IDistributedLockService service, IDatabase database, DelayedRedisSetResponse delayedResponse)
    {
        var key = CreateKey("late-success");
        var pending = service.TryAcquireAsync(key);
        try
        {
            Require(await delayedResponse.WriteResult.WaitAsync(TestTimeout),
                "The Redis SET must succeed while its response is withheld.");
            Require(await database.KeyExistsAsync(key.Value),
                "Redis must hold the lease before the client receives the SET result.");

            await using var abandoned = await pending.WaitAsync(TestTimeout);
            Require(abandoned is null, "A late response must not yield a lock handle.");
            Require(await database.KeyTimeToLiveAsync(key.Value) > TestTimeout,
                "The lease must still have enough TTL to distinguish cleanup from natural expiry.");
        }
        finally
        {
            delayedResponse.Deliver();
        }

        using var cleanupBudget = new CancellationTokenSource(TestTimeout);
        while (await database.KeyExistsAsync(key.Value).WaitAsync(cleanupBudget.Token))
            await Task.Delay(TimeSpan.FromMilliseconds(25), cleanupBudget.Token);

        Require(delayedResponse.SetCalls == 1, "The uncertain attempt must not trigger another SET.");
        Console.WriteLine("PASS late acquisition success: no handle returned, one SET submitted, lease cleaned before its TTL.");
    }

    private static DistributedLockKey CreateKey(string resource) =>
        DistributedLockKey.ForTenantResource("cluster-smoke", "catalog", Guid.NewGuid(), resource, Guid.NewGuid());

    private static async Task<IDistributedLockHandle> AcquireAsync(
        IDistributedLockService service, DistributedLockKey key) =>
        await service.TryAcquireAsync(key).WaitAsync(TestTimeout)
            ?? throw new InvalidOperationException("The initial client could not acquire an uncontested key.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
