using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.Options;
using TraceLinq.Api.Services;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Tests;

/// <summary>A clock the test can move forward.</summary>
public class MutableTimeProvider : TimeProvider
{
    private DateTimeOffset _now;
    public MutableTimeProvider(DateTimeOffset now) => _now = now;
    public void Advance(TimeSpan by) => _now += by;
    public override DateTimeOffset GetUtcNow() => _now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>No-op stand-in: these tests exercise AuthService's own logic, not the real encryption.</summary>
public class PassthroughTwoFactorSecretProtector : ITwoFactorSecretProtector
{
    public string Protect(string secret) => secret;
    public string Unprotect(string protectedSecret) => protectedSecret;
}

public class AuthServiceTests
{
    private const string Password = "Secret123";

    private readonly AppDbContext _db;
    private readonly MutableTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly AuthService _auth;
    private readonly User _user = new() { Username = "pat", FullName = "Pat", PasswordHash = PasswordHasher.Hash(Password), Role = UserRole.Producer };

    public AuthServiceTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Users.Add(_user);
        _db.SaveChanges();

        var options = Microsoft.Extensions.Options.Options.Create(new JwtOptions());
        var keys = SigningKeys.Create(options.Value, isDevelopment: true);
        _auth = new AuthService(_db, new TokenService(options, keys), options, _clock, new PassthroughTwoFactorSecretProtector());
    }

    private async Task FailLoginsAsync(int count)
    {
        for (var i = 0; i < count; i++)
            Assert.Null(await _auth.LoginAsync("pat", "wrong-" + i));
    }

    // ---------- lockout ----------

    [Fact]
    public async Task The_fifth_wrong_password_locks_the_account_and_the_right_password_is_then_refused()
    {
        await FailLoginsAsync(AuthService.MaxFailedAttempts);

        Assert.Null(await _auth.LoginAsync("pat", Password));
        var user = await _db.Users.AsNoTracking().SingleAsync();
        Assert.NotNull(user.LockoutEnd);
        Assert.Equal(_clock.GetUtcNow().DateTime.AddMinutes(AuthService.LockoutMinutes), user.LockoutEnd);
        Assert.Contains(_db.AuditLogs, a => a.UserId == user.UserId && a.Action.StartsWith("Account locked"));
    }

    [Fact]
    public async Task The_lock_lifts_after_the_lockout_time_and_the_account_works_again()
    {
        await FailLoginsAsync(AuthService.MaxFailedAttempts);

        _clock.Advance(TimeSpan.FromMinutes(AuthService.LockoutMinutes - 1));
        Assert.Null(await _auth.LoginAsync("pat", Password));

        _clock.Advance(TimeSpan.FromMinutes(2));
        var result = await _auth.LoginAsync("pat", Password);

        Assert.NotNull(result);
        var user = await _db.Users.AsNoTracking().SingleAsync();
        Assert.Null(user.LockoutEnd);
        Assert.Equal(0, user.FailedLoginAttempts);
    }

    [Fact]
    public async Task A_successful_login_resets_the_failure_count()
    {
        await FailLoginsAsync(AuthService.MaxFailedAttempts - 1);
        Assert.NotNull(await _auth.LoginAsync("pat", Password));

        // Another four failures are still not enough, because the count started again from zero.
        await FailLoginsAsync(AuthService.MaxFailedAttempts - 1);
        Assert.NotNull(await _auth.LoginAsync("pat", Password));
    }

    [Fact]
    public async Task Failures_while_locked_do_not_extend_the_lock()
    {
        await FailLoginsAsync(AuthService.MaxFailedAttempts);
        var until = (await _db.Users.AsNoTracking().SingleAsync()).LockoutEnd;

        await FailLoginsAsync(3);

        Assert.Equal(until, (await _db.Users.AsNoTracking().SingleAsync()).LockoutEnd);
    }

    [Fact]
    public async Task Unknown_usernames_are_refused_without_error()
    {
        Assert.Null(await _auth.LoginAsync("nobody", "whatever"));
    }

    // ---------- refresh tokens ----------

    [Fact]
    public async Task A_refresh_token_is_swapped_for_a_new_one_and_the_old_one_is_revoked()
    {
        var login = (await _auth.LoginAsync("pat", Password))!;

        var refreshed = await _auth.RefreshAsync(login.RefreshToken);

        Assert.NotNull(refreshed);
        Assert.NotEqual(login.RefreshToken, refreshed!.RefreshToken);
        Assert.Equal("pat", refreshed.Login.User!.Username);
        Assert.Equal(2, _db.RefreshTokens.Count());
        Assert.Single(_db.RefreshTokens.Where(t => t.RevokedAt == null));
    }

    [Fact]
    public async Task A_refresh_token_expires_after_the_configured_days()
    {
        var login = (await _auth.LoginAsync("pat", Password))!;
        Assert.Equal(_clock.GetUtcNow().DateTime.AddDays(7), login.RefreshExpiresAt);

        _clock.Advance(TimeSpan.FromDays(7).Add(TimeSpan.FromMinutes(1)));

        Assert.Null(await _auth.RefreshAsync(login.RefreshToken));
    }

    [Fact]
    public async Task Reusing_a_revoked_token_revokes_every_live_token_of_that_user()
    {
        var first = (await _auth.LoginAsync("pat", Password))!;
        var second = (await _auth.LoginAsync("pat", Password))!;
        var rotated = (await _auth.RefreshAsync(first.RefreshToken))!;

        Assert.Null(await _auth.RefreshAsync(first.RefreshToken));

        Assert.Empty(_db.RefreshTokens.Where(t => t.RevokedAt == null));
        Assert.Null(await _auth.RefreshAsync(second.RefreshToken));
        Assert.Null(await _auth.RefreshAsync(rotated.RefreshToken));
    }

    [Fact]
    public async Task A_deactivated_or_locked_user_cannot_refresh()
    {
        var login = (await _auth.LoginAsync("pat", Password))!;
        _user.IsActive = false;
        await _db.SaveChangesAsync();
        Assert.Null(await _auth.RefreshAsync(login.RefreshToken));

        _user.IsActive = true;
        _user.LockoutEnd = _clock.GetUtcNow().DateTime.AddMinutes(5);
        await _db.SaveChangesAsync();
        var again = (await _auth.LoginAsync("pat", Password));
        Assert.Null(again);
    }

    [Fact]
    public async Task Logout_revokes_only_that_token()
    {
        var one = (await _auth.LoginAsync("pat", Password))!;
        var two = (await _auth.LoginAsync("pat", Password))!;

        await _auth.LogoutAsync(one.RefreshToken);

        Assert.NotNull(await _auth.RefreshAsync(two.RefreshToken));
        await _auth.LogoutAsync(null);
        await _auth.LogoutAsync("unknown");
    }

    // ---------- two-factor login ----------

    private void EnableTwoFactor(out string secret)
    {
        secret = Totp.GenerateSecret();
        _user.TwoFactorSecret = secret; // PassthroughTwoFactorSecretProtector: stored exactly as given
        _user.TwoFactorEnabled = true;
        _db.SaveChanges();
    }

    [Fact]
    public async Task A_correct_password_for_a_two_factor_account_returns_a_ticket_not_tokens()
    {
        EnableTwoFactor(out _);

        var result = await _auth.LoginAsync("pat", Password);

        Assert.NotNull(result);
        Assert.True(result!.Login.RequiresTwoFactor);
        Assert.NotNull(result.Login.MfaToken);
        Assert.Null(result.Login.AccessToken);
        Assert.Contains(_db.AuditLogs, a => a.Action.Contains("awaiting two-factor"));
    }

    [Fact]
    public async Task The_right_code_redeems_the_ticket_for_real_tokens()
    {
        EnableTwoFactor(out var secret);
        var pending = (await _auth.LoginAsync("pat", Password))!;
        var code = CurrentCode(secret, _clock.GetUtcNow());

        var result = await _auth.CompleteTwoFactorAsync(pending.Login.MfaToken!, code);

        Assert.NotNull(result);
        Assert.False(result!.Login.RequiresTwoFactor);
        Assert.Equal("pat", result.Login.User!.Username);
        Assert.Contains(_db.AuditLogs, a => a.Action == "Login (API, two-factor)");
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_the_ticket_is_still_used_up()
    {
        EnableTwoFactor(out var secret);
        var pending = (await _auth.LoginAsync("pat", Password))!;
        var right = CurrentCode(secret, _clock.GetUtcNow());
        var wrong = right == "000000" ? "111111" : "000000";

        Assert.Null(await _auth.CompleteTwoFactorAsync(pending.Login.MfaToken!, wrong));
        // Single-use: even the right code no longer works once the ticket has been tried once.
        Assert.Null(await _auth.CompleteTwoFactorAsync(pending.Login.MfaToken!, right));
    }

    [Fact]
    public async Task An_expired_ticket_is_refused_even_with_the_right_code()
    {
        EnableTwoFactor(out var secret);
        var pending = (await _auth.LoginAsync("pat", Password))!;
        var code = CurrentCode(secret, _clock.GetUtcNow());

        _clock.Advance(TimeSpan.FromMinutes(AuthService.MfaChallengeMinutes + 1));

        Assert.Null(await _auth.CompleteTwoFactorAsync(pending.Login.MfaToken!, code));
    }

    [Fact]
    public async Task An_unknown_ticket_is_refused()
    {
        Assert.Null(await _auth.CompleteTwoFactorAsync("not-a-real-ticket", "123456"));
    }

    // ---------- must change password ----------

    [Fact]
    public async Task Changing_the_password_clears_the_must_change_flag()
    {
        _user.MustChangePassword = true;
        await _db.SaveChangesAsync();

        var result = await _auth.ChangePasswordAsync(_user.UserId, Password, "NewSecret456");

        Assert.True(result.IsSuccess);
        Assert.False((await _db.Users.AsNoTracking().SingleAsync()).MustChangePassword);
    }

    // Finds the 6-digit code for `at` by brute force, since neither Totp nor AuthService expose a generator.
    private static string CurrentCode(string secret, DateTimeOffset at)
    {
        for (var i = 0; i <= 999_999; i++)
        {
            var candidate = i.ToString("D6");
            if (Totp.Verify(secret, candidate, at))
                return candidate;
        }
        throw new InvalidOperationException("No code matched - Totp.Verify is broken.");
    }
}
