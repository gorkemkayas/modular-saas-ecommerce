namespace BuildingBlocks.Application.Abstractions.Caching;

public sealed record CacheInvalidationMessage(
    int SchemaVersion,
    Guid MessageId,
    Guid OriginInstanceId,
    CacheInvalidationKind Kind,
    string Target);