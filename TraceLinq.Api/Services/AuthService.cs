using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Options;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Api.Services;

/// <summary>A successful login or refresh: the access token for the body, the refresh token for the cookie.</summary>
public record AuthResult(LoginResponse Login, string RefreshToken, DateTime RefreshExpiresAt);

public interface IAuthService
{
    /// <summary>Returns the login result, or null when the username or password is wrong or the account is locked.</summary>
    Task<AuthResult?> LoginAsync(string username, string password, CancellationToken ct = default);

    /// <summary>
    /// Swaps a refresh token for a new access token and a new refresh token (the old one stops working).
    /// Returns null when the token is unknown, expired or already used.
    /// </summary>
    Task<AuthResult?> RefreshAsync(string refreshToken, CancellationToken ct = default);

    /// <summary>Stops a refresh token from working. Does nothing if it is unknown.</summary>
    Task LogoutAsync(string? refreshToken, CancellationToken ct = default);

    /// <summary>
    /// Changes the signed-in user's own password. Revokes every refresh token, so other sessions
    /// must sign in again. Fails if the current password is wrong.
    /// </summary>
    Task<ServiceResult<AuthResult>> ChangePasswordAsync(int userId, string? currentPassword, string? newPassword, CancellationToken ct = default);

    /// <summary>
    /// Redeems an MFA ticket from a login that needed a second factor. Returns null when the
    /// ticket is unknown, expired, or the code is wrong; the ticket is single-use either way.
    /// </summary>
    Task<AuthResult?> CompleteTwoFactorAsync(string mfaToken, string? code, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    /// <summary>Wrong passwords in a row before the account is locked.</summary>
    public const int MaxFailedAttempts = 5;

    /// <summary>How long a locked account stays locked.</summary>
    public const int LockoutMinutes = 15;

    // Checked against this when the user does not exist, so an unknown username takes about
    // as long as a wrong password and the two cannot be told apart by timing.
    private static readonly string DummyHash = PasswordHasher.Hash("not-a-real-password");

    /// <summary>How long an MFA ticket (from password-correct to code-verified) stays usable.</summary>
    public const int MfaChallengeMinutes = 5;

    private readonly AppDbContext _db;
    private readonly ITokenService _tokens;
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;
    private readonly ITwoFactorSecretProtector _twoFactorSecrets;

    public AuthService(
        AppDbContext db, ITokenService tokens, IOptions<JwtOptions> options, TimeProvider time,
        ITwoFactorSecretProtector twoFactorSecrets)
    {
        _db = db;
        _tokens = tokens;
        _options = options.Value;
        _time = time;
        _twoFactorSecrets = twoFactorSecrets;
    }

    private DateTime Now => _time.GetUtcNow().DateTime;

    public async Task<AuthResult?> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var name = username.Trim();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == name && u.IsActive, ct);

        var passwordOk = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash);
        if (user is null)
            return null;

        var now = Now;

        // A locked account refuses even the right password, and says nothing different about why.
        if (user.LockoutEnd != null && user.LockoutEnd > now)
            return null;

        if (!passwordOk)
        {
            RegisterFailedAttempt(user, now, "login");
            await _db.SaveChangesAsync(ct);
            return null;
        }

        user.FailedLoginAttempts = 0;
        user.LockoutEnd = null;

        if (user.TwoFactorEnabled)
        {
            var ticket = Base64Url(RandomNumberGenerator.GetBytes(32));
            _db.MfaChallenges.Add(new MfaChallenge
            {
                UserId = user.UserId,
                TokenHash = Hash(ticket),
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(MfaChallengeMinutes)
            });
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = user.UserId,
                Action = "Password verified; awaiting two-factor code",
                CreatedAt = now
            });
            await _db.SaveChangesAsync(ct);

            // RefreshToken/RefreshExpiresAt are unused placeholders here: the controller checks
            // Login.RequiresTwoFactor before it would ever read or cookie them.
            return new AuthResult(new LoginResponse(null, null, null, RequiresTwoFactor: true, MfaToken: ticket), "", default);
        }

        _db.AuditLogs.Add(new AuditLog { UserId = user.UserId, Action = "Login (API)", CreatedAt = now });

        var result = IssueTokens(user, now);
        await _db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<AuthResult?> CompleteTwoFactorAsync(string mfaToken, string? code, CancellationToken ct = default)
    {
        var hash = Hash(mfaToken);
        var challenge = await _db.MfaChallenges.Include(c => c.User).FirstOrDefaultAsync(c => c.TokenHash == hash, ct);
        if (challenge is null)
            return null;

        // Single-use regardless of outcome: a wrong guess does not get a second try at the same ticket.
        _db.MfaChallenges.Remove(challenge);

        var now = Now;
        var user = challenge.User;
        if (challenge.ExpiresAt <= now || !user.IsActive || string.IsNullOrEmpty(user.TwoFactorSecret)
            || !Totp.Verify(_twoFactorSecrets.Unprotect(user.TwoFactorSecret), code, new DateTimeOffset(now, TimeSpan.Zero)))
        {
            await _db.SaveChangesAsync(ct);
            return null;
        }

        _db.AuditLogs.Add(new AuditLog { UserId = user.UserId, Action = "Login (API, two-factor)", CreatedAt = now });
        var result = IssueTokens(user, now);
        await _db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<AuthResult?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken);
        var stored = await _db.RefreshTokens.Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null)
            return null;

        var now = Now;

        // A token that was already used being presented again means it may have been stolen:
        // end every session of that account.
        if (stored.RevokedAt != null)
        {
            await RevokeAllAsync(stored.UserId, now, ct);
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = stored.UserId,
                Action = "Refresh token reused: all sessions revoked",
                CreatedAt = now
            });
            await _db.SaveChangesAsync(ct);
            return null;
        }

        var user = stored.User;
        if (stored.ExpiresAt <= now || !user.IsActive || (user.LockoutEnd != null && user.LockoutEnd > now))
            return null;

        stored.RevokedAt = now;
        var result = IssueTokens(user, now);
        await _db.SaveChangesAsync(ct);
        return result;
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(refreshToken))
            return;

        var hash = Hash(refreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.RevokedAt == null, ct);
        if (stored is null)
            return;

        stored.RevokedAt = Now;
        _db.AuditLogs.Add(new AuditLog { UserId = stored.UserId, Action = "Logout (API)", CreatedAt = stored.RevokedAt.Value });
        await _db.SaveChangesAsync(ct);
    }

    public static UserDto ToDto(User u) =>
        new(u.UserId, u.Username, u.FullName, u.Role.ToString(), u.MustChangePassword, u.TwoFactorEnabled);

    public async Task<ServiceResult<AuthResult>> ChangePasswordAsync(
        int userId, string? currentPassword, string? newPassword, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return ServiceResult<AuthResult>.Fail(ErrorKind.NotFound, "User not found.");

        var now = Now;

        // A locked account cannot be used to guess the password through this endpoint either. The
        // access token outlives the lockout, so it has to be checked here.
        if (user.LockoutEnd != null && user.LockoutEnd > now)
            return ServiceResult<AuthResult>.Fail(ErrorKind.Invalid,
                "Too many wrong passwords. Try again in " + Math.Ceiling((user.LockoutEnd.Value - now).TotalMinutes) + " minute(s).",
                "CurrentPassword");

        if (!PasswordHasher.Verify(currentPassword ?? "", user.PasswordHash))
        {
            RegisterFailedAttempt(user, now, "password change");
            await _db.SaveChangesAsync(ct);
            return ServiceResult<AuthResult>.Fail(ErrorKind.Invalid, "Current password is wrong.", "CurrentPassword");
        }

        var error = UserService.CheckPassword(newPassword);
        if (error != null)
            return ServiceResult<AuthResult>.Fail(ErrorKind.Invalid, error, "NewPassword");

        user.PasswordHash = PasswordHasher.Hash(newPassword!);
        user.MustChangePassword = false;
        user.FailedLoginAttempts = 0;
        // Every other session is signed out by the password change, but this device shouldn't be
        // stuck holding an access token that still carries the old pwd_change claim until it
        // expires - issue it a fresh one (and a fresh refresh token) in the same breath.
        await RevokeAllAsync(userId, now, ct);
        var result = IssueTokens(user, now);
        _db.AuditLogs.Add(new AuditLog { UserId = userId, Action = "Password changed", CreatedAt = now });
        await _db.SaveChangesAsync(ct);

        return ServiceResult<AuthResult>.Ok(result);
    }

    // ---------- helpers ----------

    // Counts one wrong password (at login or when changing it), locking the account at the limit.
    // Added to the context; the caller saves.
    private void RegisterFailedAttempt(User user, DateTime now, string what)
    {
        user.FailedLoginAttempts++;
        if (user.FailedLoginAttempts >= MaxFailedAttempts)
        {
            user.LockoutEnd = now.AddMinutes(LockoutMinutes);
            user.FailedLoginAttempts = 0;
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = user.UserId,
                Action = "Account locked for " + LockoutMinutes + " minutes after " + MaxFailedAttempts + " failed attempts (" + what + ")",
                CreatedAt = now
            });
        }
        else
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = user.UserId,
                Action = "Failed " + what + " attempt " + user.FailedLoginAttempts + " of " + MaxFailedAttempts,
                CreatedAt = now
            });
        }
    }

    // Creates the access token and a new refresh token (saved with the next SaveChanges).
    private AuthResult IssueTokens(User user, DateTime now)
    {
        var (accessToken, expires) = _tokens.CreateAccessToken(user);

        var raw = Base64Url(RandomNumberGenerator.GetBytes(32));
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.UserId,
            TokenHash = Hash(raw),
            CreatedAt = now,
            ExpiresAt = refreshExpires
        });

        return new AuthResult(new LoginResponse(accessToken, expires, ToDto(user)), raw, refreshExpires);
    }

    private async Task RevokeAllAsync(int userId, DateTime now, CancellationToken ct)
    {
        var live = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var token in live)
            token.RevokedAt = now;
    }

    // Only the hash is stored, so a copy of the database cannot be used to refresh anyone's session.
    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
