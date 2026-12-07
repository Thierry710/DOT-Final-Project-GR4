using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TraceLinq.Api.DTOs;

namespace TraceLinq.Tests;

/// <summary>
/// Behind nginx every request reaches the API from the proxy's address, so the per-visitor rate limits only work
/// if the API reads the visitor's address from X-Forwarded-For. It must do that only for a proxy it trusts.
/// </summary>
[Collection("api")]
public class ForwardedHeadersTests : IClassFixture<ForwardedHeadersTests.ProxyFactory>
{
    /// <summary>A test host where the request's peer address can be chosen with the X-Test-Peer header.</summary>
    public class ProxyFactory : ApiFactory
    {
        public ProxyFactory() => LoginLimit = 2;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(s => s.AddTransient<IStartupFilter, FakePeerFilter>());
        }
    }

    // Runs before the app's own middleware, standing in for the TCP connection's remote address.
    private class FakePeerFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(
            Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue("X-Test-Peer", out var peer))
                    context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                return nextMiddleware();
            });
            next(app);
        };
    }

    private readonly ProxyFactory _factory;

    public ForwardedHeadersTests(ProxyFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private static async Task<HttpStatusCode> BadLogin(HttpClient c, string peer, string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest { Username = "nobody_here", Password = "wrong" })
        };
        request.Headers.Add("X-Test-Peer", peer);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return (await c.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Each_visitor_behind_a_trusted_proxy_gets_their_own_login_limit()
    {
        var client = _factory.CreateClient();
        const string proxy = "172.18.0.2"; // an address on the docker network

        Assert.Equal(HttpStatusCode.Unauthorized, await BadLogin(client, proxy, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await BadLogin(client, proxy, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await BadLogin(client, proxy, "203.0.113.1"));

        // A different visitor behind the same proxy is not affected by the first one's attempts.
        Assert.Equal(HttpStatusCode.Unauthorized, await BadLogin(client, proxy, "203.0.113.2"));
    }

    [Fact]
    public async Task A_forwarded_address_from_an_untrusted_peer_is_ignored()
    {
        var client = _factory.CreateClient();
        const string stranger = "8.8.8.8"; // not a private network, so it may not choose its own address

        Assert.Equal(HttpStatusCode.Unauthorized, await BadLogin(client, stranger, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await BadLogin(client, stranger, "198.51.100.2"));

        // Changing the claimed address does not give the stranger a fresh allowance.
        Assert.Equal(HttpStatusCode.TooManyRequests, await BadLogin(client, stranger, "198.51.100.3"));
    }

    private class BadRangeFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ForwardedHeaders:TrustedNetworks:0"] = "not-a-range" }));
        }
    }

    [Fact]
    public void A_mistyped_trusted_range_stops_the_app_from_starting()
    {
        using var factory = new BadRangeFactory();

        var error = Record.Exception(() => _ = factory.Services);

        Assert.NotNull(error);
        Assert.Contains("ForwardedHeaders:TrustedNetworks", error!.ToString());
    }
}
