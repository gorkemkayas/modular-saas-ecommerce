namespace BuildingBlocks.Infrastructure.RateLimiting;

public enum RateLimitScope
{
    Tenant,
    TenantUser,
    Ip
}