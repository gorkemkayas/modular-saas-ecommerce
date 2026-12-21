using System.Net;

namespace BuildingBlocks.Application.Abstractions.RateLimiting;

public abstract record RateLimitSubject
{
    private RateLimitSubject() {}

    public sealed record Tenant(int TenantId) : RateLimitSubject;

    public sealed record TenantUser(int TenantId, Guid UserId) : RateLimitSubject;

    public sealed record Ip(IPAddress Address) : RateLimitSubject;
}