using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Ithaca.Api.RateLimiting;

/// <summary>
/// The client's address behind Cloudflare (BE-24, issue #74; ADR-0030). Our Worker sends the visitor's IP in
/// <see cref="ClientIpHeader"/> with the shared secret <see cref="RateLimitOptions.EdgeProxyKey"/> in <see cref="KeyHeader"/>.
/// A Cloudflare address alone proves nothing: any Cloudflare customer's Worker can reach the proxied origin with any
/// headers. So, when a key is configured:
/// <list type="bullet">
/// <item>the right key → the connection's address becomes the IP the Worker sent;</item>
/// <item>anything else (no key, a wrong one, an unreadable IP) → the peer address stays, so such callers share one count;</item>
/// <item><c>X-Forwarded-For</c> is dropped, so nothing behind the edge (e.g. Docker's IPv6 proxy) can be used to forge it.</item>
/// </list>
/// Without a key (development, the local Docker stack) nothing changes: <c>X-Forwarded-For</c> from
/// <see cref="RateLimitOptions.TrustedProxyNetworks"/> as before. Both edge headers are always removed, so the key never
/// reaches the app, its logs or Sentry.
/// </summary>
public static partial class EdgeClientAddress
{
    public const string KeyHeader = "X-Ithaca-Edge-Key";
    public const string ClientIpHeader = "X-Ithaca-Client-IP";

    /// <summary>A key mismatch is logged at most this often, so a drifted key is visible without flooding the logs.</summary>
    private static readonly TimeSpan MismatchLogInterval = TimeSpan.FromMinutes(1);

    /// <summary>Runs before <c>UseForwardedHeaders</c>.</summary>
    public static IApplicationBuilder UseEdgeClientAddress(this IApplicationBuilder app)
    {
        var key = app.ApplicationServices.GetRequiredService<IOptions<RateLimitOptions>>().Value.EdgeProxyKey;
        var keyBytes = string.IsNullOrEmpty(key) ? null : Encoding.UTF8.GetBytes(key);
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(EdgeClientAddress));
        var time = app.ApplicationServices.GetRequiredService<TimeProvider>();
        var lastMismatchLog = long.MinValue;
        return app.Use((context, next) =>
        {
            if (!Apply(context.Request.Headers, context.Connection, keyBytes))
            {
                // Our Worker always sends both headers, so a client IP without the right key is a drifted key (or
                // someone guessing): everyone then shares the Cloudflare addresses' counts. Never log the key.
                var now = time.GetTimestamp();
                var last = Interlocked.Read(ref lastMismatchLog);
                if ((last == long.MinValue || time.GetElapsedTime(last, now) >= MismatchLogInterval)
                    && Interlocked.CompareExchange(ref lastMismatchLog, now, last) == last)
                {
                    LogKeyMismatch(logger);
                }
            }

            return next(context);
        });
    }

    /// <summary>False when a client IP came without the configured key (a mismatch worth a warning).</summary>
    private static bool Apply(IHeaderDictionary headers, ConnectionInfo connection, byte[]? key)
    {
        var sentKey = headers[KeyHeader].ToString();
        var sentIp = headers[ClientIpHeader].ToString();
        headers.Remove(KeyHeader);
        headers.Remove(ClientIpHeader);
        if (key is null)
        {
            return true;
        }

        headers.Remove("X-Forwarded-For");
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sentKey), key))
        {
            return sentIp.Length == 0;
        }

        if (IPAddress.TryParse(sentIp, out var client))
        {
            connection.RemoteIpAddress = client;
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A client IP arrived without the right edge key: per-IP rate limits fall back to the proxy address. Check that RateLimits:EdgeProxyKey matches the Worker's EDGE_KEY.")]
    private static partial void LogKeyMismatch(ILogger logger);
}
