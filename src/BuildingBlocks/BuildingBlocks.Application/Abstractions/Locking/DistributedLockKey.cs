namespace BuildingBlocks.Application.Abstractions.Locking;

public sealed class DistributedLockKey
{
    private DistributedLockKey(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static DistributedLockKey ForTenantResource(
        string environment,
        string module,
        Guid tenantId,
        string resource,
        Guid resourceId)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID must not be empty.", nameof(tenantId));

        if (resourceId == Guid.Empty)
            throw new ArgumentException("Resource ID must not be empty.", nameof(resourceId));

        var environmentSegment = NormalizeSegment(environment, nameof(environment));
        var moduleSegment = NormalizeSegment(module, nameof(module));
        var resourceSegment = NormalizeSegment(resource, nameof(resource));

        var value = $"ecommerce:{environmentSegment}:lock:{moduleSegment}:tenant:{tenantId:D}:{resourceSegment}:{resourceId:D}";

        return new DistributedLockKey(value);
    }

    private static string NormalizeSegment(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);

        if (value.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_'))
        {
            throw new ArgumentException(
                "Use only ASCII letters, digits, hyphens, and underscores.",
                parameterName);
        }

        return value.ToLowerInvariant();
    }
}