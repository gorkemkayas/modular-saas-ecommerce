using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ECommerce.API.Extensions;

public static class TrustedProxyExtensions
{
    public static void UseTrustedProxyForwarding(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection("ReverseProxy:KnownProxies")
            .GetChildren()
            .Select(entry => entry.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();

        if (proxies.Length == 0)
            return;

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = 1
        };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        foreach (var proxy in proxies)
        {
            if (!IPAddress.TryParse(proxy, out var address))
                throw new InvalidOperationException("ReverseProxy:KnownProxies must contain valid IP addresses.");

            options.KnownProxies.Add(address);
        }

        app.UseForwardedHeaders(options);
    }
}
