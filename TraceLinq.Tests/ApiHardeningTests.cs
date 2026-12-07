using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

/// <summary>Behaviour added after the system audit: UTC timestamps, a minimal public trace, order access and races.</summary>
[Collection("api")]
public class ApiHardeningTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiHardeningTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private static string DaysAgo(int n) => DateOnly.FromDateTime(DateTime.Today.AddDays(-n)).ToString("yyyy-MM-dd");

    private async Task<string> RegisterBatchAsync(HttpClient producer)
    {
        var response = await producer.PostAsJsonAsync("/api/batches", new
        {
            variety = "Arabica",
            quantity = 500,
            unit = "kg",
            originLocation = "Musanze Washing Station",
            harvestDate = DaysAgo(10),
            orderId = _factory.OrderId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BatchDetailDto>(Json.Options))!.BatchId;
    }

    private static object Processing() => new
    {
        method = "Wet",
        startDate = DaysAgo(9),
        endDate = DaysAgo(2),
        outputWeight = 480,
        moisturePercent = 11.0,
        facility = "Musanze Washing Station"
    };

    // ---------- timestamps ----------

    [Fact]
    public async Task Every_timestamp_is_sent_as_utc_with_a_Z()
    {
        var producer = await _factory.ClientForAsync("producer1");
        await RegisterBatchAsync(producer);
        var admin = await _factory.ClientForAsync("admin");

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "client1", Password = ApiFactory.Password });
        var bodies = new[]
        {
            await login.Content.ReadAsStringAsync(),
            await (await admin.GetAsync("/api/audit-logs?pageSize=100")).Content.ReadAsStringAsync(),
            await (await admin.GetAsync("/api/users?pageSize=100")).Content.ReadAsStringAsync(),
            await (await admin.GetAsync("/api/batches?pageSize=100")).Content.ReadAsStringAsync(),
            await (await admin.GetAsync("/api/orders?pageSize=100")).Content.ReadAsStringAsync()
        };

        var stamps = bodies.SelectMany(b => Regex.Matches(b, "\"(?:createdAt|expiresAt|occurredAt)\":\"([^\"]+)\"").Select(m => m.Groups[1].Value)).ToList();
        Assert.NotEmpty(stamps);
        Assert.All(stamps, s => Assert.EndsWith("Z", s));
        Assert.All(stamps, s => Assert.True(DateTime.TryParse(s, out _), s));
    }

    [Fact]
    public async Task A_timestamp_is_close_to_now_in_utc()
    {
        var before = DateTime.UtcNow.AddMinutes(-1);
        var producer = await _factory.ClientForAsync("producer1");
        var id = await RegisterBatchAsync(producer);

        var json = await producer.GetStringAsync($"/api/batches/{id}");
        using var doc = JsonDocument.Parse(json);
        var created = doc.RootElement.GetProperty("timeline")[0].GetProperty("occurredAt").GetDateTimeOffset();

        Assert.InRange(created.UtcDateTime, before, DateTime.UtcNow.AddMinutes(1));
    }

    // ---------- public trace ----------

    [Fact]
    public async Task The_public_trace_shows_only_the_id_the_stage_and_the_timeline()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var id = await RegisterBatchAsync(producer);
        await producer.PostAsJsonAsync($"/api/batches/{id}/processing", Processing());

        var response = await _factory.CreateClient().GetAsync($"/api/trace/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "batchId", "status", "timeline" }, keys);
        foreach (var step in doc.RootElement.GetProperty("timeline").EnumerateArray())
            Assert.Equal(new[] { "occurredAt", "status" }, step.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
    }

    // ---------- who can read orders ----------

    [Theory]
    [InlineData("inspector1")]
    [InlineData("warehouse1")]
    public async Task Inspectors_and_warehouse_staff_cannot_read_orders(string user)
    {
        var client = await _factory.ClientForAsync(user);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/orders/{_factory.OrderId}")).StatusCode);
    }

    [Theory]
    [InlineData("producer1")]
    [InlineData("admin")]
    [InlineData("client1")]
    public async Task Clients_producers_and_admins_can_read_orders(string user)
    {
        var client = await _factory.ClientForAsync(user);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/orders/{_factory.OrderId}")).StatusCode);
    }

    // ---------- races ----------

    [Fact]
    public async Task Two_requests_for_the_same_step_cannot_both_succeed()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var id = await RegisterBatchAsync(producer);

        var results = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => producer.PostAsJsonAsync($"/api/batches/{id}/processing", Processing())));

        var codes = results.Select(r => r.StatusCode).ToList();
        Assert.Single(codes, c => c == HttpStatusCode.OK);
        Assert.All(codes.Where(c => c != HttpStatusCode.OK), c => Assert.Equal(HttpStatusCode.Conflict, c));
        // The batch moved exactly once. (The in-memory test database has no transactions, so a rejected
        // save can leave a stray stage event behind there; SQL Server rolls the whole save back.)
        var batch = _factory.WithDb(db => db.Batches.Single(b => b.BatchId == id));
        Assert.Equal(BatchStatus.Processed, batch.Status);
        Assert.Equal(1, batch.Version);
    }

    [Fact]
    public async Task A_stale_write_to_a_batch_is_caught_by_its_version()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var id = await RegisterBatchAsync(producer);

        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();
        var db1 = first.ServiceProvider.GetRequiredService<TraceLinq.Data.AppDbContext>();
        var db2 = second.ServiceProvider.GetRequiredService<TraceLinq.Data.AppDbContext>();
        var seenByFirst = await db1.Batches.SingleAsync(b => b.BatchId == id);
        var seenBySecond = await db2.Batches.SingleAsync(b => b.BatchId == id);

        seenBySecond.Status = BatchStatus.Processed;
        seenBySecond.Version++;
        await db2.SaveChangesAsync();

        seenByFirst.Status = BatchStatus.Processed;
        seenByFirst.Version++;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db1.SaveChangesAsync());
    }
}

/// <summary>The change-password endpoint has its own, low limit because each try guesses the current password.</summary>
[Collection("api")]
public class ChangePasswordRateLimitTests : IClassFixture<ChangePasswordRateLimitTests.LowLimitFactory>
{
    public class LowLimitFactory : ApiFactory
    {
        public LowLimitFactory() => ChangePasswordLimit = 3;
    }

    private readonly LowLimitFactory _factory;

    public ChangePasswordRateLimitTests(LowLimitFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    [Fact]
    public async Task Change_password_is_limited_and_tells_the_client_when_to_retry()
    {
        var client = await _factory.ClientForAsync("client2");
        var attempt = new { currentPassword = "wrong-guess1", newPassword = "Fresh4567" };

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/change-password", attempt)).StatusCode);

        var blocked = await client.PostAsJsonAsync("/api/auth/change-password", attempt);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.RetryAfter is not null);
    }
}
