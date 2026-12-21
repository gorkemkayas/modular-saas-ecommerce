namespace ECommerce.API.RateLimiting;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RateLimitPolicyAttribute : Attribute
{
    public RateLimitPolicyAttribute(string policyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        PolicyName = policyName;
    }

    public string PolicyName { get; }
}
