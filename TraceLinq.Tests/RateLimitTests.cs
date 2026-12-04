using System.Net;
using System.Net.Http.Json;
using TraceLinq.Api.DTOs;

namespace TraceLinq.Tests;

/// <summary>Uses its own API instance with tiny limits so the limiter is easy to trip.</summary>
[Collection("api")]
public class RateLimitTests : IClassFixture<RateLimitTests.LowLimitFactory>
{
    public class LowLimitFactory : ApiFactory
    {
        public LowLimitFactory()
        {
            LoginLimit = 3;
            TraceLimit = 3;
        }
    }

    private readonly LowLimitFactory _factory;

    public RateLimitTests(LowLimitFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    [Fact]
    public async Task Login_is_limited_and_tells_the_client_when_to_retry()
    {
        var client = _factory.CreateClient();
        var attempt = new LoginRequest { Username = "producer1", Password = "wrong" };

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", attempt)).StatusCode);

        var blocked = await client.PostAsJsonAsync("/api/auth/login", attempt);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.RetryAfter is not null);
    }

    [Fact]
    public async Task Public_trace_is_limited()
    {
        var client = _factory.CreateClient();

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/trace/BT-00000000-001")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/trace/BT-00000000-001")).StatusCode);
    }

    [Fact]
    public async Task Other_endpoints_are_not_affected_by_the_login_limit()
    {
        var client = _factory.CreateClient();
        // Not rate limited: unauthenticated but reachable, any number of times.
        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/batches")).StatusCode);
    }
}
