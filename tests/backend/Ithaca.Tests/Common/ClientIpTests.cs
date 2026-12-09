using System.Net;
using Ithaca.Api.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Ithaca.Tests.Common;

/// <summary>
/// BE-24 (issue #74): the client address per-IP rate limits count by, through the API's real middleware order
/// (<c>UseEdgeClientAddress</c>, then <c>UseForwardedHeaders</c>). In production the peer is a Cloudflare address and our
/// Worker vouches for the client with a shared secret; a Cloudflare address alone proves nothing.
/// </summary>
public sealed class ClientIpTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef-test-key";
    private const string Client = "203.0.113.7";
    private const string Forged = "198.51.100.9";
    private const string CloudflareEdge = "172.70.1.1";
    private const string DockerGateway = "172.18.0.1";
    private const string LocalNginx = "172.18.0.5";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly Warnings _warnings = new();

    private sealed record Seen(string? Ip, IHeaderDictionary Headers);

    public void Dispose() => _warnings.Dispose();

    /// <summary>Warning-and-above messages the API logged.</summary>
    private sealed class Warnings : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                lock (Messages)
                {
                    Messages.Add(formatter(state, exception));
                }
            }
        }

        public void Dispose()
        {
        }
    }

    private ServiceProvider Services(string? edgeProxyKey)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RateLimits:TrustedProxyNetworks:0"] = "10.0.0.0/8",
            ["RateLimits:TrustedProxyNetworks:1"] = "172.16.0.0/12",
            ["RateLimits:TrustedProxyNetworks:2"] = "192.168.0.0/16",
            ["RateLimits:EdgeProxyKey"] = edgeProxyKey,
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(_warnings))
            .AddSingleton<TimeProvider>(_time)
            .AddIthacaRateLimits(configuration)
            .BuildServiceProvider();
    }

    /// <summary>The API's first middlewares, in Program.cs order, ending where the app would start.</summary>
    private static RequestDelegate Pipeline(IServiceProvider services, Action<Seen> seen)
    {
        var app = new ApplicationBuilder(services);
        app.UseEdgeClientAddress();
        app.UseForwardedHeaders();
        app.Run(context =>
        {
            seen(new Seen(context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers));
            return Task.CompletedTask;
        });
        return app.Build();
    }

    private static async Task<Seen> SendAsync(RequestDelegate pipeline, IServiceProvider services, Func<Seen?> seen, string peer, (string Name, string Value)[] headers)
    {
        var context = new DefaultHttpContext { RequestServices = services, Connection = { RemoteIpAddress = IPAddress.Parse(peer) } };
        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        await pipeline(context);
        return seen().ShouldNotBeNull();
    }

    private async Task<Seen> SendAsync(string? edgeProxyKey, string peer, params (string Name, string Value)[] headers)
    {
        await using var services = Services(edgeProxyKey);
        Seen? seen = null;
        return await SendAsync(Pipeline(services, s => seen = s), services, () => seen, peer, headers);
    }

    private static (string, string) EdgeKey(string key) => (EdgeClientAddress.KeyHeader, key);

    private static (string, string) EdgeIp(string ip) => (EdgeClientAddress.ClientIpHeader, ip);

    private static (string, string) ForwardedFor(string value) => ("X-Forwarded-For", value);

    [Fact]
    public async Task FromOurWorker_TheClientIsUsed() =>
        (await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Client))).Ip.ShouldBe(Client);

    [Fact]
    public async Task FromOurWorker_OverIPv6_TheClientIsUsed() =>
        (await SendAsync(Key, "2606:4700:10::6816:1", EdgeKey(Key), EdgeIp("2001:db8::7"))).Ip.ShouldBe("2001:db8::7");

    [Fact]
    public async Task FromOurWorker_AForwardedForBesideIt_IsIgnored() =>
        (await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Client), ForwardedFor(Forged))).Ip.ShouldBe(Client);

    [Fact]
    public async Task AnotherCloudflareWorker_WithoutTheKey_CantChooseItsAddress()
    {
        var noKey = await SendAsync(Key, CloudflareEdge, EdgeIp(Forged), ForwardedFor(Forged));
        var wrongKey = await SendAsync(Key, CloudflareEdge, EdgeKey(Key[..^1] + "x"), EdgeIp(Forged), ForwardedFor(Forged));

        noKey.Ip.ShouldBe(CloudflareEdge, "callers without the key share the peer's count");
        wrongKey.Ip.ShouldBe(CloudflareEdge);
    }

    [Fact]
    public async Task InProduction_ForwardedForFromAPrivatePeer_IsIgnored() =>
        // e.g. Docker's IPv6 proxy, whose gateway address is in a trusted private range.
        (await SendAsync(Key, DockerGateway, ForwardedFor(Forged))).Ip.ShouldBe(DockerGateway);

    [Fact]
    public async Task TheRightKey_WithAnUnreadableIp_KeepsThePeer() =>
        (await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp("not an ip"))).Ip.ShouldBe(CloudflareEdge);

    [Fact]
    public async Task TwoClientsThroughOurWorker_AreTwoAddresses()
    {
        var first = await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Client));
        var second = await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Forged));

        first.Ip.ShouldNotBe(second.Ip, "each gets its own per-IP count");
    }

    [Fact]
    public async Task TheEdgeHeaders_NeverReachTheApp()
    {
        var seen = await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Client));

        seen.Headers.ContainsKey(EdgeClientAddress.KeyHeader).ShouldBeFalse();
        seen.Headers.ContainsKey(EdgeClientAddress.ClientIpHeader).ShouldBeFalse();
    }

    [Fact]
    public async Task WithoutAKey_LocalNginx_WorksAsBefore() =>
        (await SendAsync(null, LocalNginx, ForwardedFor(Client))).Ip.ShouldBe(Client);

    [Fact]
    public async Task WithoutAKey_EdgeHeaders_AreIgnoredAndRemoved()
    {
        var seen = await SendAsync(null, LocalNginx, EdgeKey(Key), EdgeIp(Forged));

        seen.Ip.ShouldBe(LocalNginx);
        seen.Headers.ContainsKey(EdgeClientAddress.KeyHeader).ShouldBeFalse();
    }

    [Fact]
    public async Task AKeyMismatch_IsLoggedAtMostOncePerMinute_WithoutTheKey()
    {
        await using var services = Services(Key);
        Seen? seen = null;
        var pipeline = Pipeline(services, s => seen = s);
        (string, string)[] drifted = [EdgeKey("an-old-key-0123456789abcdef0123456789"), EdgeIp(Client)];

        await SendAsync(pipeline, services, () => seen, CloudflareEdge, drifted);
        await SendAsync(pipeline, services, () => seen, CloudflareEdge, drifted);
        _warnings.Messages.Count.ShouldBe(1, "repeats within a minute are not logged again");

        _time.Advance(TimeSpan.FromMinutes(1));
        await SendAsync(pipeline, services, () => seen, CloudflareEdge, drifted);

        _warnings.Messages.Count.ShouldBe(2);
        _warnings.Messages.ShouldAllBe(m => m.Contains("RateLimits:EdgeProxyKey") && !m.Contains("an-old-key"));
    }

    [Fact]
    public async Task TheRightKey_OrNoClientIp_LogsNothing()
    {
        await SendAsync(Key, CloudflareEdge, EdgeKey(Key), EdgeIp(Client));
        await SendAsync(Key, CloudflareEdge); // e.g. the deploy's health check straight to the origin

        _warnings.Messages.ShouldBeEmpty();
    }

    [Fact]
    public void AShortKey_FailsAtStartup()
    {
        using var services = Services("too-short");

        var error = Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<RateLimitOptions>>().Value);

        error.Message.ShouldContain("RateLimits:EdgeProxyKey");
    }
}
