using System.Net;

namespace Kvasir.Integrations;

/// <summary>
/// The HTTP settings the clients of connected tools should run on. The clients check every
/// request and response themselves, and this handler makes sure the transport cannot quietly
/// do more than they asked for.
/// </summary>
public static class IntegrationHttp
{
    /// <summary>
    /// Creates a handler that never follows redirects, keeps no cookies, sends no ambient
    /// credentials (machine, proxy or pre-authenticated), and limits connect time and header size.
    /// </summary>
    /// <remarks>
    /// Give every tool client an <see cref="HttpClient"/> built on this handler. They
    /// refuse any redirected answer whatever they run on, but only this handler stops the
    /// redirected request from being sent in the first place.
    /// </remarks>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        // A redirect is how a trusted host hands a request to an untrusted one. The clients treat
        // any 3xx as an error, and this makes sure no second request is ever sent.
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        DefaultProxyCredentials = null,
        PreAuthenticate = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        AutomaticDecompression = DecompressionMethods.All,
        // Kilobytes. Response bodies are capped by the clients as they read them.
        MaxResponseHeadersLength = 64,
        ResponseDrainTimeout = TimeSpan.FromSeconds(2),
        MaxResponseDrainSize = 64 * 1024,
        // Pick up DNS changes; these are long-lived singletons in the app.
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
    };
}
