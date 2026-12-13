namespace BuildingBlocks.Application.Abstractions.Caching;

public sealed class CacheKey(string environment)
{
    public string ForTenantResource(
        string module,
        int schemaVersion,
        Guid tenantId,
        string resource,
        Guid resourceId)
    {
        return FormattableString.Invariant(
            $"ecommerce:{environment}:{module}:v{schemaVersion}:tenant:{tenantId:D}:{resource}:{resourceId:D}");
    }

    public string ForTenantCollection(
        string module,
        int schemaVersion,
        Guid tenantId,
        string resource)
    {
        return FormattableString.Invariant(
            $"ecommerce:{environment}:{module}:v{schemaVersion}:tenant:{tenantId:D}:{resource}");
    }
}