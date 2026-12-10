namespace BuildingBlocks.Infrastructure.Caching;

public sealed class RedisOptions
{
    public const string SectionName = "Caching:Redis";
    public bool Enabled { get; set; }
    public string[] Endpoints { get; set; } = [];
    public string? Password { get; set; }
    public bool Ssl { get; set; }
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public bool AbortOnConnectFail {get;set;} = false;
    public int ConnectRetry { get; set; } = 3;
    public string ClientName { get; set; } = "ecommerce-api";
}