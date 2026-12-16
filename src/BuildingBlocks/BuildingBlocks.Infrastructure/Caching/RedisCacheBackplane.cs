using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingBlocks.Application.Abstractions.Caching;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Caching;

internal sealed class RedisCacheBackplane(
    IConnectionMultiplexer connection,
    CacheBackplaneContext context) : ICacheBackplane
{
    internal static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<CacheInvalidationKind>(
                JsonNamingPolicy.CamelCase,
                allowIntegerValues: false)
        }
    };

    public async ValueTask PublishAsync(
        CacheInvalidationMessage message,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var payload = JsonSerializer.Serialize(message, SerializerOptions);
        var channel = RedisChannel.Literal(context.ChannelName);

        await connection.GetSubscriber()
            .PublishAsync(channel, payload)
            .WaitAsync(cancellationToken);
    }
}
