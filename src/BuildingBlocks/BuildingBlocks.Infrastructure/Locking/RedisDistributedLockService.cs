using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Locking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Locking;

internal sealed class RedisDistributedLockService(
    IConnectionMultiplexer connection,
    IOptions<DistributedLockOptions> options,
    ILogger<RedisDistributedLockService> logger) : IDistributedLockService
{

    // Lua scripts for atomicity.
    private const string ReleaseScript = """
                                         if redis.call('GET', KEYS[1]) == ARGV[1] then
                                             return redis.call('DEL', KEYS[1])
                                         end

                                         return 0
                                         """;

    private const string RenewScript = """
                                       if redis.call('GET', KEYS[1]) == ARGV[1] then
                                           return redis.call('PEXPIRE', KEYS[1], ARGV[2])
                                       end

                                       return 0
                                       """;

    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        DistributedLockKey key,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken.ThrowIfCancellationRequested();

        var settings = options.Value;
        var elapsed = Stopwatch.StartNew();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(settings.AcquisitionTimeout);

        var retryCeilingMs = settings.InitialRetryDelay.TotalMilliseconds;
        var maxRetryMs = settings.MaxRetryDelay.TotalMilliseconds;
        var leaseMs = settings.LeaseDuration.Ticks / TimeSpan.TicksPerMillisecond;
        Task<string?>? pendingAttempt = null;

        try
        {
            while (elapsed.Elapsed < settings.AcquisitionTimeout)
            {
                budget.Token.ThrowIfCancellationRequested();

                var attemptStartedAt = Stopwatch.GetTimestamp();
                pendingAttempt = TryAcquireOnceAsync(key);
                var ownerToken = await pendingAttempt.WaitAsync(budget.Token);

                budget.Token.ThrowIfCancellationRequested();

                var remaining = settings.AcquisitionTimeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    _ = ReleaseAbandonedAttemptAsync(key, pendingAttempt);
                    return null;
                }

                if (ownerToken is not null)
                {
                    if (Stopwatch.GetElapsedTime(attemptStartedAt).TotalMilliseconds >= leaseMs)
                    {
                        _ = ReleaseAbandonedAttemptAsync(key, pendingAttempt);
                        throw new TimeoutException(
                            "The Redis lock response arrived after the usable lease window.");
                    }

                    return new RedisDistributedLockHandle(this, key, ownerToken);
                }

                pendingAttempt = null;

                var jitteredDelayMs = retryCeilingMs * (0.5 + Random.Shared.NextDouble() * 0.5);
                var delayMs = Math.Min(Math.Max(1, jitteredDelayMs), remaining.TotalMilliseconds);

                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), budget.Token);

                retryCeilingMs = Math.Min(retryCeilingMs * 2, maxRetryMs);
            }
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested)
        {
            if (pendingAttempt is not null)
                _ = ReleaseAbandonedAttemptAsync(key, pendingAttempt);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    internal async Task<string?> TryAcquireOnceAsync(DistributedLockKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        var leaseDuration = options.Value.LeaseDuration;
        var ownerToken = Guid.NewGuid().ToString("N");

        var acquired = await connection.GetDatabase().StringSetAsync(
            key.Value,
            ownerToken,
            expiry: leaseDuration,
            when: When.NotExists);

        return acquired ? ownerToken : null;
    }

    internal async Task<bool> TryReleaseAsync(
        DistributedLockKey key,
        string ownerToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerToken);

        var result = await connection.GetDatabase().ScriptEvaluateAsync(
            ReleaseScript,
            keys: new RedisKey[] { key.Value },
            values: new RedisValue[] { ownerToken });

        return (long)result == 1;
    }

    internal async Task<bool> TryRenewAsync(
        DistributedLockKey key,
        string ownerToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerToken);

        var leaseMilliseconds =
            options.Value.LeaseDuration.Ticks / TimeSpan.TicksPerMillisecond;

        var result = await connection.GetDatabase().ScriptEvaluateAsync(
            RenewScript,
            keys: new RedisKey[] { key.Value },
            values: new RedisValue[] { ownerToken, leaseMilliseconds });

        return (long)result == 1;
    }

    private async Task ReleaseAbandonedAttemptAsync(
        DistributedLockKey key,
        Task<string?> attempt)
    {
        try
        {
            var ownerToken = await attempt;

            if (ownerToken is not null)
                await TryReleaseAsync(key, ownerToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Could not confirm cleanup of an abandoned Redis lock attempt ({ExceptionType}).",
                exception.GetType().Name);
        }
    }
}