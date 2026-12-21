using System.Net;
using BuildingBlocks.Application.Abstractions.RateLimiting;

namespace BuildingBlocks.Infrastructure.RateLimiting;

public sealed class RateLimitKeyBuilder(string environment)
{
    private readonly string _prefix = $"ecommerce:{NormalizeSegment(environment, nameof(environment))}:ratelimit:v1";

    public string Create(string policyName, RateLimitSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        var policy = NormalizeSegment(policyName, nameof(policyName));
        var identity = subject switch
        {
            RateLimitSubject.Tenant tenant =>
                FormattableString.Invariant($"tenant:{tenant.TenantId}"),
            RateLimitSubject.TenantUser tenantUser =>
                FormattableString.Invariant($"tenant-user:{tenantUser.TenantId}:{tenantUser.UserId:D}"),
            RateLimitSubject.Ip ip => FormatIp(ip.Address),
            _ => throw new ArgumentException("Unsupported rate limit subject.", nameof(subject))
        };

        return $"{_prefix}:{policy}:{identity}";
    }

    private static string FormatIp(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        var bytes = address.GetAddressBytes();
        var family = bytes.Length == 4 ? "v4" : "v6";
        return $"ip:{family}:{Convert.ToHexStringLower(bytes)}";
    }

    private static string NormalizeSegment(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);

        if (value.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_'))
        {
            throw new ArgumentException(
                "Use only ASCII letters, digits, hyphens, and underscores.", parameterName);
        }

        return value.ToLowerInvariant();
    }
}
