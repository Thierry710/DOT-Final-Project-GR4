using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TraceLinq.Api.DTOs;

namespace TraceLinq.Tests;

/// <summary>Refresh tokens (httpOnly cookie) and account lockout, over real HTTP.</summary>
[Collection("api")]
public class ApiSessionTests : IClassFixture<ApiFactory>
{
    private const string Cookie = "refresh_token";

    private readonly ApiFactory _factory;

    public ApiSessionTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    // A client that does NOT manage cookies itself, so each test controls exactly which cookie is sent.
    private HttpClient Plain() => _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private static Task<HttpResponseMessage> Login(HttpClient c, string user, string password = ApiFactory.Password) =>
        c.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = user, Password = password });

    private static string? RefreshValue(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Select(v => v.Split(';')[0]).FirstOrDefault(v => v.StartsWith(Cookie + "="))?[(Cookie.Length + 1)..]
            : null;

    private static string? RawSetCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.FirstOrDefault(v => v.StartsWith(Cookie + "=")) : null;

    private static Task<HttpResponseMessage> Refresh(HttpClient c, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        if (cookie != null) request.Headers.Add("Cookie", $"{Cookie}={cookie}");
        return c.SendAsync(request);
    }

    private static Task<HttpResponseMessage> Logout(HttpClient c, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        if (cookie != null) request.Headers.Add("Cookie", $"{Cookie}={cookie}");
        return c.SendAsync(request);
    }

    // ---------- the cookie ----------

    [Fact]
    public async Task Login_sets_an_httpOnly_strict_cookie_scoped_to_auth_and_keeps_the_token_out_of_the_body()
    {
        var response = await Login(Plain(), "producer1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = RawSetCookie(response)!;
        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        var token = RefreshValue(response)!;
        Assert.True(token.Length >= 40);
        Assert.DoesNotContain(token, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_failed_login_sets_no_cookie()
    {
        var response = await Login(Plain(), "producer1", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(RawSetCookie(response));
    }

    [Fact]
    public async Task Only_a_hash_of_the_refresh_token_is_stored()
    {
        var token = RefreshValue(await Login(Plain(), "inspector1"))!;

        var stored = _factory.WithDb(db => db.RefreshTokens.Select(t => t.TokenHash).ToList());

        Assert.DoesNotContain(token, stored);
        Assert.All(stored, h => Assert.Equal(64, h.Length));
    }

    // ---------- refreshing ----------

    [Fact]
    public async Task Refresh_gives_a_new_working_access_token_and_a_new_cookie()
    {
        var plain = Plain();
        var first = await Login(plain, "producer1");
        var firstToken = (await first.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!.AccessToken;
        var cookie = RefreshValue(first)!;

        var refreshed = await Refresh(plain, cookie);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var body = (await refreshed.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.NotEqual(firstToken, body.AccessToken);
        Assert.Equal("producer1", body.User!.Username);
        var newCookie = RefreshValue(refreshed)!;
        Assert.NotEqual(cookie, newCookie);

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await plain.SendAsync(me)).StatusCode);
    }

    [Fact]
    public async Task Without_a_cookie_or_with_a_made_up_one_refresh_is_a_401()
    {
        var plain = Plain();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, "not-a-real-token")).StatusCode);
    }

    [Fact]
    public async Task A_refresh_token_works_once_and_reusing_it_ends_every_session()
    {
        var plain = Plain();
        var original = RefreshValue(await Login(plain, "warehouse1"))!;
        var rotated = RefreshValue(await Refresh(plain, original))!;

        // Someone presents the old token again: treated as theft.
        var reuse = await Refresh(plain, original);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        // The new token, which was fine a moment ago, is now dead too.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, rotated)).StatusCode);

        var admin = await _factory.ClientForAsync("admin");
        var log = (await admin.GetFromJsonAsync<PagedResult<AuditLogDto>>(
            $"/api/audit-logs?userId={_factory.UserId("warehouse1")}&pageSize=100", Json.Options))!;
        Assert.Contains(log.Items, a => a.Action.StartsWith("Refresh token reused"));
    }

    [Fact]
    public async Task Logout_ends_the_session_and_clears_the_cookie()
    {
        var plain = Plain();
        var cookie = RefreshValue(await Login(plain, "producer2"))!;

        var response = await Logout(plain, cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, cookie)).StatusCode);
    }

    [Fact]
    public async Task Logging_out_without_a_session_is_harmless()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await Logout(Plain(), null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Logout(Plain(), "nonsense")).StatusCode);
    }

    [Fact]
    public async Task Deactivating_an_account_kills_its_refresh_token()
    {
        var admin = await _factory.ClientForAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/users",
            new { username = "to_deactivate", fullName = "Temp", password = "Secret123", role = "Producer" });
        var user = (await created.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!;
        var plain = Plain();
        var cookie = RefreshValue(await Login(plain, "to_deactivate", "Secret123"))!;

        await admin.PostAsync($"/api/users/{user.UserId}/deactivate", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, cookie)).StatusCode);
    }

    [Fact]
    public async Task A_role_change_kills_the_refresh_token_so_the_old_role_cannot_be_renewed()
    {
        var admin = await _factory.ClientForAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/users",
            new { username = "to_promote", fullName = "Temp", password = "Secret123", role = "Producer" });
        var user = (await created.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!;
        var plain = Plain();
        var cookie = RefreshValue(await Login(plain, "to_promote", "Secret123"))!;

        await admin.PutAsJsonAsync($"/api/users/{user.UserId}/role", new { role = "Warehouse" });

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(plain, cookie)).StatusCode);
    }

    // ---------- lockout ----------

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_password()
    {
        var admin = await _factory.ClientForAsync("admin");
        await admin.PostAsJsonAsync("/api/users",
            new { username = "lock_me", fullName = "Temp", password = "Secret123", role = "Client" });
        var plain = Plain();

        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login(plain, "lock_me", "wrong" + i)).StatusCode);

        // Fourth failure so far: the right password still works (and resets the count).
        Assert.Equal(HttpStatusCode.OK, (await Login(plain, "lock_me", "Secret123")).StatusCode);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login(plain, "lock_me", "wrong" + i)).StatusCode);

        var locked = await Login(plain, "lock_me", "Secret123");
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Null(RawSetCookie(locked));

        // The lock is on that account only.
        Assert.Equal(HttpStatusCode.OK, (await Login(plain, "client2")).StatusCode);
    }
}
