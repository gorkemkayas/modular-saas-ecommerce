using BuildingBlocks.Infrastructure.RateLimiting;

namespace ECommerce.API.RateLimiting;

public static class ApiRateLimitPolicies
{
    public const string TenantApi = "TenantApi";
    public const string PublicApi = "PublicApi";
    public const string TenantlessApi = "TenantlessApi";
    public const string InventoryRead = "InventoryRead";
    public const string AuthEntry = "AuthEntry";
    public const string AuthSession = "AuthSession";
    public const string PaymentWebhook = "PaymentWebhook";
    public const string NotificationWebhook = "NotificationWebhook";
    public const string CheckoutCallback = "CheckoutCallback";
    public const string InternalIntegration = "InternalIntegration";

    public static void AddApiRateLimitPolicyValidation(this IServiceCollection services)
    {
        var options = services.AddOptions<RateLimitingOptions>();
        foreach (var (name, scope) in new (string, RateLimitScope)[]
        {
            (TenantApi, RateLimitScope.TenantUser),
            (InventoryRead, RateLimitScope.TenantUser),
            (PublicApi, RateLimitScope.Ip),
            (TenantlessApi, RateLimitScope.Ip),
            (AuthEntry, RateLimitScope.Ip),
            (AuthSession, RateLimitScope.Ip),
            (PaymentWebhook, RateLimitScope.Ip),
            (NotificationWebhook, RateLimitScope.Ip),
            (CheckoutCallback, RateLimitScope.Ip),
            (InternalIntegration, RateLimitScope.Ip)
        })
        {
            options.Validate(
                settings => !settings.Enabled || settings.Policies?.Any(policy =>
                    string.Equals(policy.Key, name, StringComparison.OrdinalIgnoreCase) && policy.Value?.Scope == scope) == true,
                $"RateLimiting:Policies:{name} must define a policy with scope {scope}.");
        }
    }
}
