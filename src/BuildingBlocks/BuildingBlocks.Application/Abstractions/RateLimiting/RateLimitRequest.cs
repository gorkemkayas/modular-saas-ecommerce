namespace BuildingBlocks.Application.Abstractions.RateLimiting;

public sealed record RateLimitRequest(
    string PolicyName,
    RateLimitSubject Subject);
