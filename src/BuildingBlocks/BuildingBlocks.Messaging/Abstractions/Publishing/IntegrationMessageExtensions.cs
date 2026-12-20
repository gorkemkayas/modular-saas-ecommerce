using System.Text.Json;
using BuildingBlocks.Messaging.Abstractions.Events;

namespace BuildingBlocks.Messaging.Abstractions.Publishing;

public static class IntegrationMessageExtensions
{
    public static TEvent ReadEvent<TEvent>(this IntegrationMessage message)
        where TEvent : class, IIntegrationEvent
    {
        TEvent? payload;
        try
        {
            payload = JsonSerializer.Deserialize<TEvent>(message.Payload, JsonSerializerOptions.Web);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid integration event payload.", exception);
        }

        // Broker timestamps have second precision, while the JSON payload retains fractional seconds.
        if (payload is null || payload.Id == Guid.Empty || payload.Id != message.Id ||
            payload.EventType != message.EventType || payload.EventType != message.RoutingKey ||
            payload.OccurredOnUtc.Kind != DateTimeKind.Utc || message.OccurredOnUtc.Kind != DateTimeKind.Utc ||
            payload.OccurredOnUtc.Ticks / TimeSpan.TicksPerSecond != message.OccurredOnUtc.Ticks / TimeSpan.TicksPerSecond)
            throw new InvalidDataException("Integration event does not match its envelope.");

        return payload;
    }
}
