using System.Diagnostics;
using BuildingBlocks.Application.Abstractions.Locking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RedLockNet;
using RedLockNet.SERedis;
using RedLockNet.SERedis.Configuration;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Locking;

internal sealed class RedLockNetDistributedLockService : IDistributedLockService, IAsyncDisposable
{
    private readonly DistributedLockOptions _settings;
    private readonly ILogger<RedLockNetDistributedLockService> _logger;
    private readonly Task<ConnectionMultiplexer>[] _connections;
    private readonly Task<RedLockFactory> _factory;

    public RedLockNetDistributedLockService(
        IOptions<DistributedLockOptions> options,
        ILogger<RedLockNetDistributedLockService> logger)
    {
        _settings = options.Value;
        _logger = logger;
        var redis = _settings.RedLockNet;
        _connections = redis.Endpoints.Select(endpoint =>
        {
            var configuration = new ConfigurationOptions
            {
                EndPoints = { endpoint },
                Password = redis.Password,
                Ssl = redis.Ssl,
                AbortOnConnectFail = false,
                ConnectRetry = 1,
                ConnectTimeout = redis.TimeoutMilliseconds,
                SyncTimeout = redis.TimeoutMilliseconds,
                AsyncTimeout = redis.TimeoutMilliseconds,
                BacklogPolicy = BacklogPolicy.FailFast
            };

            return ConnectionMultiplexer.ConnectAsync(configuration);
        }).ToArray();
        _factory = CreateFactoryAsync();
    }

    private async Task<RedLockFactory> CreateFactoryAsync()
    {
        var connections = await Task.WhenAll(_connections);
        // One quorum attempt per token. The caller owns retry timing and cancellation.
        return RedLockFactory.Create(
            connections.Select(connection => new RedLockMultiplexer(connection)).ToList(),
            new RedLockRetryConfiguration(retryCount: 1));
    }

    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        DistributedLockKey key,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken.ThrowIfCancellationRequested();

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(_settings.AcquisitionTimeout);
        var elapsed = Stopwatch.StartNew();
        var ceiling = _settings.InitialRetryDelay.TotalMilliseconds;
        Task<IRedLock>? pending = null;
        try
        {
            var factory = await _factory.WaitAsync(budget.Token);
            while (elapsed.Elapsed < _settings.AcquisitionTimeout)
            {
                budget.Token.ThrowIfCancellationRequested();
                var started = Stopwatch.GetTimestamp();
                pending = factory.CreateLockAsync(key.Value, _settings.LeaseDuration);
                var lease = await pending.WaitAsync(budget.Token);
                budget.Token.ThrowIfCancellationRequested();
                if (elapsed.Elapsed >= _settings.AcquisitionTimeout)
                    break;

                if (lease.IsAcquired)
                {
                    // Scheduling can delay our continuation beyond the original validity window.
                    var usableMs = _settings.LeaseDuration.TotalMilliseconds * 0.99 - 2;
                    if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= usableMs)
                        break;

                    pending = null;
                    return new RedLockNetDistributedLockHandle(lease, _settings.LeaseDuration);
                }

                pending = null;
                await lease.DisposeAsync().AsTask().WaitAsync(budget.Token);
                var delay = Math.Min(ceiling * (0.5 + Random.Shared.NextDouble() * 0.5),
                    _settings.AcquisitionTimeout.TotalMilliseconds);
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1, delay)), budget.Token);
                ceiling = Math.Min(ceiling * 2, _settings.MaxRetryDelay.TotalMilliseconds);
            }
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            if (pending is not null)
                _ = DisposeLateResultAsync(pending);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    private async Task DisposeLateResultAsync(Task<IRedLock> pending)
    {
        try
        {
            var lease = await pending;
            await lease.DisposeAsync();
        }
        catch (Exception exception)
        {
            _logger.LogWarning("RedLock.net late acquisition cleanup failed ({ErrorType}).",
                exception.GetType().Name);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            (await _factory).Dispose();
        }
        finally
        {
            foreach (var connection in _connections)
            {
                if (!connection.IsCompletedSuccessfully)
                    continue;

                var multiplexer = await connection;
                await multiplexer.DisposeAsync();
            }
        }
    }
}
