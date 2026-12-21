using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.RateLimiting;

public sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
{
    public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
    {
        if (!options.Enabled)
            return ValidateOptionsResult.Success;

        const string policiesPath = $"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.Policies)}";

        if (options.Policies is not { Count: > 0 })
            return ValidateOptionsResult.Fail($"{policiesPath} must contain at least one policy.");

        var errors = new List<string>();

        foreach (var (policyName, policy) in options.Policies)
        {
            if (string.IsNullOrWhiteSpace(policyName))
                errors.Add($"{policiesPath} contains a blank policy name.");

            var policyPath = $"{policiesPath}:{policyName}";

            if (policy is null)
            {
                errors.Add($"{policyPath} must define a policy.");
                continue;
            }

            if (policy.Capacity < 1)
                errors.Add($"{policyPath}:{nameof(policy.Capacity)} must be at least 1.");

            if (!double.IsFinite(policy.RefillTokensPerSecond) || policy.RefillTokensPerSecond <= 0)
                errors.Add($"{policyPath}:{nameof(policy.RefillTokensPerSecond)} must be finite and greater than 0.");
            else if (policy.Capacity >= 1 &&
                     Math.Ceiling((policy.Capacity / policy.RefillTokensPerSecond) * 1000) >
                     RateLimitPolicyOptions.MaxBucketDurationMilliseconds)
                errors.Add($"{policyPath}:{nameof(policy.RefillTokensPerSecond)} is too low for the configured capacity. "
                    + $"An empty bucket must refill within {RateLimitPolicyOptions.MaxBucketDurationMilliseconds} milliseconds.");

            if (policy.Scope is not { } scope || !Enum.IsDefined(scope))
                errors.Add($"{policyPath}:{nameof(policy.Scope)} must be a defined rate limit scope.");

            if (policy.FailureMode is not { } failureMode || !Enum.IsDefined(failureMode))
                errors.Add($"{policyPath}:{nameof(policy.FailureMode)} must be a defined rate limit failure mode.");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
