namespace BuildingBlocks.Application.Abstractions.Caching;

public static class CacheKey
{
    public static string ForTenantResource(
        string environment,
        string module,
        int schemaVersion,
        Guid tenantId,
        string resource,
        Guid resourceId)
    {
        return FormattableString.Invariant(
            $"ecommerce:{environment}:{module}:v{schemaVersion}:tenant:{tenantId:D}:{resource}:{resourceId:D}");
    }
}