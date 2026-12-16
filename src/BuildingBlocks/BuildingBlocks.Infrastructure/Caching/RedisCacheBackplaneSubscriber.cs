using System.Text.Json;
using BuildingBlocks.Application.Abstractions.Caching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class RedisCacheBackplaneSubscriber(
    IConnectionMultiplexer connection,
    CacheBackplaneContext context,
    IMemoryCache memoryCache,
    ILogger<RedisCacheBackplaneSubscriber> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var subscriber = connection.GetSubscriber();
        var channel = RedisChannel.Literal(context.ChannelName);

        try
        {
            try
            {
                await subscriber.SubscribeAsync(channel, OnMessage)
                    .WaitAsync(stoppingToken);
            }
            catch (Exception exception) when (
                exception is RedisConnectionException or RedisTimeoutException)
            {
                logger.LogWarning(
                    exception,
                    "Initial cache backplane subscription failed on channel {Channel}",
                    channel.ToString());
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal host shutdown.
        }
        finally
        {
            await subscriber.UnsubscribeAsync(channel, OnMessage);
        }
    }

    private void OnMessage(RedisChannel channel, RedisValue payload)
    {
        CacheInvalidationMessage? notification;

        try
        {
            notification = JsonSerializer.Deserialize<CacheInvalidationMessage>(
                payload.ToString(),
                RedisCacheBackplane.SerializerOptions);
        }
        catch (JsonException)
        {
            logger.LogDebug(
                "Ignoring malformed cache backplane notification on channel {Channel}",
                channel.ToString());
            return;
        }

        if (notification is null ||
            notification.SchemaVersion != 1 ||
            notification.MessageId == Guid.Empty ||
            notification.OriginInstanceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(notification.Target))
        {
            logger.LogDebug(
                "Ignoring invalid cache backplane notification on channel {Channel}",
                channel.ToString());
            return;
        }

        if (notification.Kind != CacheInvalidationKind.Key ||
            notification.OriginInstanceId == context.InstanceId)
        {
            return;
        }

        memoryCache.Remove(notification.Target);

        logger.LogDebug(
            "Received cache backplane notification on channel {Channel}",
            channel.ToString());
    }
}
