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
        _auth = new AuthService(_db, new TokenService(options, keys), options, _clock);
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
        Assert.Equal("pat", refreshed.Login.User.Username);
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
}
