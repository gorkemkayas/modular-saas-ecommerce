namespace BuildingBlocks.Infrastructure.RateLimiting;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; }

    public Dictionary<string, RateLimitPolicyOptions> Policies { get; set; } = new();
}
