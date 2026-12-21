using System.Globalization;
using BuildingBlocks.Application.Abstractions.Authentication;
using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Application.Abstractions.Tenancy;
using BuildingBlocks.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace ECommerce.API.RateLimiting;

public sealed class DistributedRateLimitingMiddleware(
    RequestDelegate next,
    IOptions<RateLimitingOptions> options)
{
    private readonly Dictionary<string, RateLimitPolicyOptions> _policies =
        new(options.Value.Policies, StringComparer.OrdinalIgnoreCase);

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUser currentUser,
        ITenantContext tenantContext,
        IRateLimiter limiter)
    {
        var endpoint = context.GetEndpoint();
        var policyName = endpoint?.Metadata.GetMetadata<RateLimitPolicyAttribute>()?.PolicyName;
        if (policyName is null && endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
        {
            policyName = (currentUser.IsAuthenticated, HasTenantUser(currentUser, tenantContext)) switch
            {
                (false, _) => ApiRateLimitPolicies.PublicApi,
                (true, true) => ApiRateLimitPolicies.TenantApi,
                _ => ApiRateLimitPolicies.TenantlessApi
            };
        }

        if (policyName is null)
        {
            await next(context);
            return;
        }

        if (!_policies.TryGetValue(policyName, out var policy))
            throw new InvalidOperationException($"Rate limit policy '{policyName}' is not configured.");

        var subject = ResolveSubject(policy.Scope, context, currentUser, tenantContext);
        if (subject is null)
        {
            await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "The request has no identity for the rate limit policy.")
                .ExecuteAsync(context);
            return;
        }

        var result = await limiter.TryAcquireAsync(
            new RateLimitRequest(policyName, subject), context.RequestAborted);

        switch (result)
        {
            case RateLimitResult.Allowed:
            case RateLimitResult.Unavailable when policy.FailureMode == RateLimitFailureMode.FailOpen:
                await next(context);
                break;

            case RateLimitResult.Rejected rejected:
                var retrySeconds = Math.Ceiling(rejected.RetryAfter.TotalSeconds);
                context.Response.Headers[HeaderNames.RetryAfter] =
                    retrySeconds.ToString(CultureInfo.InvariantCulture);
                await Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Too many requests.")
                    .ExecuteAsync(context);
                break;

            case RateLimitResult.Unavailable when policy.FailureMode == RateLimitFailureMode.FailClosed:
                await Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Rate limiting is temporarily unavailable.")
                    .ExecuteAsync(context);
                break;

            default:
                throw new InvalidOperationException("Unexpected rate limit result or failure mode.");
        }
    }

    private static bool HasTenantUser(ICurrentUser currentUser, ITenantContext tenantContext) =>
        tenantContext.TenantId.HasValue && currentUser.UserId is { } userId && userId != Guid.Empty;

    private static RateLimitSubject? ResolveSubject(
        RateLimitScope? scope,
        HttpContext context,
        ICurrentUser currentUser,
        ITenantContext tenantContext) => scope switch
    {
        RateLimitScope.Tenant => tenantContext.TenantId is { } tenantId
            ? new RateLimitSubject.Tenant(tenantId)
            : null,
        RateLimitScope.TenantUser => tenantContext.TenantId is { } tenantId &&
            currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId != Guid.Empty
            ? new RateLimitSubject.TenantUser(tenantId, userId)
            : null,
        RateLimitScope.Ip => context.Connection.RemoteIpAddress is { } address
            ? new RateLimitSubject.Ip(address)
            : null,
        _ => throw new InvalidOperationException("Unexpected rate limit policy scope.")
    };
}
