namespace BuildingBlocks.Infrastructure.Locking;

public sealed class RedLockNetOptions
{
    public string[] Endpoints { get; set; } = [];
    public string? Password { get; set; }
    public bool Ssl { get; set; }
    public int TimeoutMilliseconds { get; set; } = 1000;

    internal bool HasIndependentEndpoints(string[] clusterEndpoints)
    {
        if (Endpoints.Length != 5)
            return false;

        var seen = new HashSet<string>(clusterEndpoints, StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in Endpoints)
        {
            if (string.IsNullOrWhiteSpace(endpoint))
                return false;

            var parts = endpoint.Split(':');
            if (parts.Length != 2 || Uri.CheckHostName(parts[0]) is not (UriHostNameType.Dns or UriHostNameType.IPv4)
                || !ushort.TryParse(parts[1], out var port) || port == 0 || parts[1] != port.ToString()
                || !seen.Add(endpoint))
                return false;
        }

        return true;
    }
}
