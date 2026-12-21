using BuildingBlocks.Application.Abstractions.RateLimiting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.RateLimiting;

public sealed class RedisRateLimiter(
    IConnectionMultiplexer connection,
    IOptions<RateLimitingOptions> options,
    RateLimitKeyBuilder keyBuilder) : IRateLimiter
{
    private const string ScriptResourceName = "BuildingBlocks.Infrastructure.RateLimiting.TokenBucket.lua";

    private static readonly string TokenBucketScript = LoadScript();

    private readonly Dictionary<string, RateLimitPolicyOptions> _policies =
        new(options.Value.Policies, StringComparer.OrdinalIgnoreCase);

    public async Task<RateLimitResult> TryAcquireAsync(
        RateLimitRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.PolicyName) ||
            !_policies.TryGetValue(request.PolicyName, out var policy))
        {
            throw new ArgumentException("The request must name a configured rate limit policy.", nameof(request));
        }

        if ((policy.Scope, request.Subject) is not
            ((RateLimitScope.Tenant, RateLimitSubject.Tenant) or
             (RateLimitScope.TenantUser, RateLimitSubject.TenantUser) or
             (RateLimitScope.Ip, RateLimitSubject.Ip)))
        {
            throw new ArgumentException("The request subject does not match the rate limit policy scope.", nameof(request));
        }

        var key = keyBuilder.Create(request.PolicyName, request.Subject);
        RedisResult result;
        try
        {
            result = await connection.GetDatabase().ScriptEvaluateAsync(
                TokenBucketScript,
                keys: [key],
                values: [policy.Capacity, policy.RefillTokensPerSecond],
                flags: CommandFlags.NoScriptCache | CommandFlags.CommandRetryNever)
                .WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RedisConnectionException or RedisTimeoutException
            or RedisServerException { Kind: RedisErrorKind.ClusterDown })
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new RateLimitResult.Unavailable();
        }

        var values = (RedisResult[]?)result;
        if (values is not { Length: 2 })
            throw new InvalidOperationException("The token bucket script returned an unexpected result.");

        return ((long)values[0], (long)values[1]) switch
        {
            (1, 0) => new RateLimitResult.Allowed(),
            (0, > 0 and <= RateLimitPolicyOptions.MaxBucketDurationMilliseconds) =>
                new RateLimitResult.Rejected(TimeSpan.FromTicks((long)values[1] * TimeSpan.TicksPerMillisecond)),
            _ => throw new InvalidOperationException("The token bucket script returned an invalid decision or retry duration.")
        };
    }

    private static string LoadScript()
    {
        using var stream = typeof(RedisRateLimiter).Assembly.GetManifestResourceStream(ScriptResourceName)
            ?? throw new InvalidOperationException("The token bucket script resource was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
