using BuildingBlocks.Application.Abstractions.Authentication;
using BuildingBlocks.Application.Abstractions.RateLimiting;
using BuildingBlocks.Application.Abstractions.Tenancy;
using BuildingBlocks.Infrastructure.RateLimiting;
using ECommerce.API.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace ECommerce.API.UnitTests.RateLimiting;

[TestClass]
public sealed class DistributedRateLimitingMiddlewareTests
{
    [TestMethod]
    [DataRow("Allowed", RateLimitFailureMode.FailClosed, 200, true, null)]
    [DataRow("Rejected", RateLimitFailureMode.FailOpen, 429, false, "1")]
    [DataRow("Unavailable", RateLimitFailureMode.FailOpen, 200, true, null)]
    [DataRow("Unavailable", RateLimitFailureMode.FailClosed, 503, false, null)]
    public async Task InvokeAsync_AppliesPolicyDecision(
        string decision, RateLimitFailureMode failureMode, int statusCode, bool shouldContinue, string? retryAfter)
    {
        using var services = CreateRequestServices();
        using var cancellation = new CancellationTokenSource();
        var context = CreateContext(services, "inventoryread");
        using var body = context.Response.Body;
        context.RequestAborted = cancellation.Token;
        var userId = Guid.NewGuid();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(user => user.IsAuthenticated).Returns(true);
        currentUser.SetupGet(user => user.UserId).Returns(userId);
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.SetupGet(tenant => tenant.TenantId).Returns(42);
        var result = decision switch
        {
            "Allowed" => (RateLimitResult)new RateLimitResult.Allowed(),
            "Rejected" => new RateLimitResult.Rejected(TimeSpan.FromMilliseconds(300)),
            "Unavailable" => new RateLimitResult.Unavailable(),
            _ => throw new ArgumentOutOfRangeException(nameof(decision))
        };
        var limiter = new Mock<IRateLimiter>(MockBehavior.Strict);
        var request = new RateLimitRequest("inventoryread", new RateLimitSubject.TenantUser(42, userId));
        limiter.Setup(service => service.TryAcquireAsync(request, cancellation.Token)).ReturnsAsync(result);
        var nextCalled = false;
        var middleware = CreateMiddleware(failureMode, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, currentUser.Object, tenantContext.Object, limiter.Object);

        Assert.AreEqual(statusCode, context.Response.StatusCode);
        Assert.AreEqual(shouldContinue, nextCalled);
        Assert.AreEqual(retryAfter ?? string.Empty, context.Response.Headers.RetryAfter.ToString());
        limiter.Verify(service => service.TryAcquireAsync(request, cancellation.Token), Times.Once);
    }

    [TestMethod]
    [DataRow(null, 200, true)]
    [DataRow("InventoryRead", 403, false)]
    public async Task InvokeAsync_DoesNotConsumeTokensWithoutASelectedPolicyOrRequiredIdentity(
        string? policyName, int statusCode, bool shouldContinue)
    {
        using var services = CreateRequestServices();
        var context = CreateContext(services, policyName);
        using var body = context.Response.Body;
        var limiter = new Mock<IRateLimiter>(MockBehavior.Strict);
        var nextCalled = false;
        var middleware = CreateMiddleware(RateLimitFailureMode.FailClosed, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, Mock.Of<ICurrentUser>(), Mock.Of<ITenantContext>(), limiter.Object);

        Assert.AreEqual(statusCode, context.Response.StatusCode);
        Assert.AreEqual(shouldContinue, nextCalled);
        limiter.VerifyNoOtherCalls();
    }

    private static DistributedRateLimitingMiddleware CreateMiddleware(
        RateLimitFailureMode failureMode, RequestDelegate next)
    {
        var options = new RateLimitingOptions
        {
            Enabled = true,
            Policies = new Dictionary<string, RateLimitPolicyOptions>
            {
                ["InventoryRead"] = new()
                {
                    Capacity = 20,
                    RefillTokensPerSecond = 2,
                    Scope = RateLimitScope.TenantUser,
                    FailureMode = failureMode
                }
            }
        };
        return new DistributedRateLimitingMiddleware(next, new OptionsWrapper<RateLimitingOptions>(options));
    }

    private static ServiceProvider CreateRequestServices() =>
        new ServiceCollection().AddLogging().AddOptions().AddProblemDetails().BuildServiceProvider();

    private static DefaultHttpContext CreateContext(IServiceProvider services, string? policyName)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        if (policyName is not null)
        {
            context.SetEndpoint(new Endpoint(
                null, new EndpointMetadataCollection(new RateLimitPolicyAttribute(policyName)), policyName));
        }

        return context;
    }
}
