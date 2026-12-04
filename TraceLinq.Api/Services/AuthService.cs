using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Api.Services;

public interface IAuthService
{
    /// <summary>Returns the login result, or null when the username or password is wrong.</summary>
    Task<LoginResponse?> LoginAsync(string username, string password, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    // Checked against this when the user does not exist, so an unknown username takes about
    // as long as a wrong password and the two cannot be told apart by timing.
    private static readonly string DummyHash = PasswordHasher.Hash("not-a-real-password");

    private readonly AppDbContext _db;
    private readonly ITokenService _tokens;

    public AuthService(AppDbContext db, ITokenService tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    public async Task<LoginResponse?> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var name = username.Trim();
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == name && u.IsActive, ct);

        var passwordOk = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash);
        if (user is null || !passwordOk)
            return null;

        _db.AuditLogs.Add(new AuditLog { UserId = user.UserId, Action = "Login (API)" });
        await _db.SaveChangesAsync(ct);

        var (token, expires) = _tokens.CreateAccessToken(user);
        return new LoginResponse(token, expires, ToDto(user));
    }

    public static UserDto ToDto(User u) => new(u.UserId, u.Username, u.FullName, u.Role.ToString());
}
