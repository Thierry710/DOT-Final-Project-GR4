using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

/// <summary>Changing, resetting and unlocking passwords, and what each one writes to the audit log.</summary>
[Collection("api")]
public class ApiPasswordTests : IClassFixture<ApiFactory>
{
    private const string Old = "Secret123";
    private const string New = "Fresh4567";
    private const string Cookie = "refresh_token";

    private readonly ApiFactory _factory;
    private int _counter;

    public ApiPasswordTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private string NewName(string prefix) => prefix + "_" + Interlocked.Increment(ref _counter) + "_" + Guid.NewGuid().ToString("N")[..6];

    // No cookie jar, so each test controls exactly which refresh cookie is sent.
    private HttpClient Plain() => _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private async Task<(string Username, int UserId)> CreateUserAsync(UserRole role = UserRole.Client)
    {
        var admin = await _factory.ClientForAsync("admin");
        var name = NewName("pw");
        var response = await admin.PostAsJsonAsync("/api/users",
            new { username = name, fullName = "Temp Person", password = Old, role = role.ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = (await response.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!;
        return (name, user.UserId);
    }

    private static Task<HttpResponseMessage> Login(HttpClient c, string user, string password) =>
        c.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = user, Password = password });

    // Signs in and returns a client that sends the access token, plus the refresh cookie.
    private async Task<(HttpClient Client, string? Cookie)> SignIn(string user, string password)
    {
        var response = await Login(Plain(), user, password);
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var v)
            ? v.Select(x => x.Split(';')[0]).FirstOrDefault(x => x.StartsWith(Cookie + "="))
            : null;
        var authed = Plain();
        authed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (authed, cookie);
    }

    private static Task<HttpResponseMessage> ChangePassword(HttpClient c, string current, string next) =>
        c.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = current, newPassword = next });

    private static async Task<bool> HasError(HttpResponseMessage response, string field)
    {
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Json.Options);
        return problem != null && problem.Errors.Keys.Any(k => k.Equals(field, StringComparison.OrdinalIgnoreCase));
    }

    private List<string> AuditFor(int userId) =>
        _factory.WithDb(db => db.AuditLogs.Where(a => a.UserId == userId).OrderBy(a => a.LogId).Select(a => a.Action).ToList());

    // ---------- change password ----------

    [Fact]
    public async Task Changing_a_password_switches_it_ends_other_sessions_and_is_audited()
    {
        var (name, id) = await CreateUserAsync();
        var (_, otherSessionCookie) = await SignIn(name, Old);
        var (me, _) = await SignIn(name, Old);

        // This device gets a fresh access token and refresh cookie in the same response, so it
        // isn't left holding one that still carries the old must-change-password claim.
        var change = await ChangePassword(me, Old, New);
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Plain(), name, Old)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, New)).StatusCode);

        // The other session's refresh token no longer works.
        var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refresh.Headers.Add("Cookie", otherSessionCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Plain().SendAsync(refresh)).StatusCode);

        Assert.Contains("Password changed", AuditFor(id));
    }

    [Fact]
    public async Task A_wrong_current_password_is_refused_and_changes_nothing()
    {
        var (name, _) = await CreateUserAsync();
        var (me, _) = await SignIn(name, Old);

        var response = await ChangePassword(me, "not-the-password1", New);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await HasError(response, "CurrentPassword"));
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, Old)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Plain(), name, New)).StatusCode);
    }

    [Theory]
    [InlineData("short1")]       // under 8 characters
    [InlineData("onlyletters")]  // no digit
    [InlineData("12345678")]     // no letter
    public async Task A_weak_new_password_is_refused(string weak)
    {
        var (name, _) = await CreateUserAsync();
        var (me, _) = await SignIn(name, Old);

        var response = await ChangePassword(me, Old, weak);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await HasError(response, "NewPassword"));
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, Old)).StatusCode);
    }

    [Fact]
    public async Task Change_password_needs_a_signed_in_user()
    {
        var response = await ChangePassword(_factory.CreateClient(), Old, New);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Guessing_the_current_password_locks_the_account_like_a_wrong_login_does()
    {
        var (name, id) = await CreateUserAsync();
        var (me, _) = await SignIn(name, Old);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await ChangePassword(me, "wrong-guess" + i, New)).StatusCode);

        // Locked now: even the correct current password is refused, and so is signing in.
        var locked = await ChangePassword(me, Old, New);
        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Plain(), name, Old)).StatusCode);
        Assert.Contains(AuditFor(id), a => a.StartsWith("Account locked"));

        // The password was never changed.
        var admin = await _factory.ClientForAsync("admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/users/{id}/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, Old)).StatusCode);
    }

    // ---------- admin reset ----------

    [Theory]
    [InlineData("producer1")]
    [InlineData("client1")]
    public async Task Only_an_admin_can_reset_or_unlock(string user)
    {
        var client = await _factory.ClientForAsync(user);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/users/1/reset-password", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/users/1/unlock", null)).StatusCode);
    }

    [Fact]
    public async Task A_reset_gives_a_working_temporary_password_once_and_ends_sessions()
    {
        var (name, id) = await CreateUserAsync();
        var (_, cookie) = await SignIn(name, Old);
        var admin = await _factory.ClientForAsync("admin");

        var response = await admin.PostAsync($"/api/users/{id}/reset-password", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var temporary = (await response.Content.ReadFromJsonAsync<ResetPasswordResponse>(Json.Options))!.TemporaryPassword;
        Assert.True(temporary.Length >= 12);
        Assert.Contains(temporary, c => char.IsLetter(c));
        Assert.Contains(temporary, c => char.IsDigit(c));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Plain(), name, Old)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, temporary)).StatusCode);

        var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refresh.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Plain().SendAsync(refresh)).StatusCode);

        // The audit trail says who did it, and never contains the password.
        var adminLog = AuditFor(_factory.UserId("admin"));
        Assert.Contains(adminLog, a => a.StartsWith("Password reset by admin: " + name));
        Assert.DoesNotContain(adminLog.Concat(AuditFor(id)), a => a.Contains(temporary));
    }

    [Fact]
    public async Task Two_resets_give_different_passwords_and_an_unknown_account_is_a_404()
    {
        var (_, id) = await CreateUserAsync();
        var admin = await _factory.ClientForAsync("admin");

        var first = (await (await admin.PostAsync($"/api/users/{id}/reset-password", null)).Content.ReadFromJsonAsync<ResetPasswordResponse>(Json.Options))!;
        var second = (await (await admin.PostAsync($"/api/users/{id}/reset-password", null)).Content.ReadFromJsonAsync<ResetPasswordResponse>(Json.Options))!;

        Assert.NotEqual(first.TemporaryPassword, second.TemporaryPassword);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/users/999999/reset-password", null)).StatusCode);
    }

    // ---------- unlock ----------

    [Fact]
    public async Task An_unlocked_account_cannot_be_unlocked_and_a_locked_one_shows_as_locked_until_cleared()
    {
        var (name, id) = await CreateUserAsync();
        var admin = await _factory.ClientForAsync("admin");

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/users/{id}/unlock", null)).StatusCode);

        for (var i = 0; i < 5; i++)
            await Login(Plain(), name, "wrong" + i);

        var listed = (await admin.GetFromJsonAsync<PagedResult<UserAdminDto>>($"/api/users?pageSize=100", Json.Options))!;
        Assert.True(listed.Items.Single(u => u.UserId == id).IsLocked);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Plain(), name, Old)).StatusCode);

        var unlocked = await admin.PostAsync($"/api/users/{id}/unlock", null);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.False((await unlocked.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!.IsLocked);
        Assert.Equal(HttpStatusCode.OK, (await Login(Plain(), name, Old)).StatusCode);
        Assert.Contains(AuditFor(_factory.UserId("admin")), a => a.StartsWith("Lockout cleared by admin: " + name));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/users/999999/unlock", null)).StatusCode);
    }

    // ---------- audit trail ----------

    [Fact]
    public async Task Failed_logins_and_logout_are_written_to_the_audit_log()
    {
        var (name, id) = await CreateUserAsync();
        var plain = Plain();

        await Login(plain, name, "wrong1");
        await Login(plain, name, "wrong2");
        var (_, cookie) = await SignIn(name, Old);
        var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", cookie);
        await plain.SendAsync(logout);

        var log = AuditFor(id);
        Assert.Contains("Failed login attempt 1 of 5", log);
        Assert.Contains("Failed login attempt 2 of 5", log);
        Assert.Contains("Login (API)", log);
        Assert.Contains("Logout (API)", log);
    }
}
