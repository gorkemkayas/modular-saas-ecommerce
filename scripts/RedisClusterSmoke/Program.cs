using StackExchange.Redis;

var password = Environment.GetEnvironmentVariable("REDIS_PASSWORD");
if (string.IsNullOrWhiteSpace(password))
{
    password = "ecommerce-dev-only";
}
var host = Environment.GetEnvironmentVariable("REDIS_HOST");
if (string.IsNullOrWhiteSpace(host))
{
    host = "redis-7000";
}

var options = new ConfigurationOptions
{
    Password = password,
    AbortOnConnectFail = true,
    ConnectTimeout = 5000,
    ConnectRetry = 1,
    AsyncTimeout = 5000
};

options.EndPoints.Add(host, 7000);

using var connection = await ConnectionMultiplexer.ConnectAsync(options);
var database = connection.GetDatabase(0);
var latency = await database.PingAsync();

var value = await database.StringGetAsync("foo");
Console.WriteLine($"GET foo result: {(value.IsNull ? "(nil)" : value.ToString())}");

Console.WriteLine($"Redis PING succeeded in {latency.TotalMilliseconds:F0} ms.");
var connectedServers = 0;
foreach (var endpoint in connection.GetEndPoints())
{
    var server = connection.GetServer(endpoint);
    Console.WriteLine($"{endpoint} ({endpoint.GetType().Name}) connected={server.IsConnected}");
    if (server.IsConnected)
    {
        connectedServers++;
    }
}

if (connectedServers < 6)
{
    throw new InvalidOperationException($"Expected six connected Redis nodes, found {connectedServers}.");
}
