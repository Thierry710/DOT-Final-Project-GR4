using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Api.Services;

public interface IUserService
{
    Task<PagedResult<UserAdminDto>> ListAsync(UserRole? role, bool? isActive, int page, int pageSize, CancellationToken ct = default);
    Task<ServiceResult<UserAdminDto>> GetAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<UserAdminDto>> CreateAsync(int adminId, CreateUserRequest request, CancellationToken ct = default);
    Task<ServiceResult<UserAdminDto>> ChangeRoleAsync(int adminId, int userId, ChangeRoleRequest request, CancellationToken ct = default);
    Task<ServiceResult<UserAdminDto>> SetActiveAsync(int adminId, int userId, bool active, CancellationToken ct = default);
    Task<PagedResult<AuditLogDto>> ListAuditLogsAsync(int? userId, string? batchId, int page, int pageSize, CancellationToken ct = default);
}

/// <summary>
/// Account management for admins. Every change is written to the audit log, and an admin cannot
/// lock themselves out by changing or deactivating their own account.
/// </summary>
public partial class UserService : IUserService
{
    public const int MaxPageSize = 100;

    [GeneratedRegex("^[A-Za-z0-9._-]{3,50}$")]
    private static partial Regex UsernamePattern();

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public UserService(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    private DateTime Now => _time.GetLocalNow().DateTime;

    public async Task<PagedResult<UserAdminDto>> ListAsync(
        UserRole? role, bool? isActive, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.Users.AsNoTracking().AsQueryable();
        if (role != null)
            query = query.Where(u => u.Role == role);
        if (isActive != null)
            query = query.Where(u => u.IsActive == isActive);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(u => u.Username)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserAdminDto(u.UserId, u.Username, u.FullName, u.Role, u.IsActive, u.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<UserAdminDto>(items, page, pageSize, total);
    }

    public async Task<ServiceResult<UserAdminDto>> GetAsync(int userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId, ct);
        return user is null ? Fail(ErrorKind.NotFound, "User not found.") : ServiceResult<UserAdminDto>.Ok(ToDto(user));
    }

    public async Task<ServiceResult<UserAdminDto>> CreateAsync(
        int adminId, CreateUserRequest request, CancellationToken ct = default)
    {
        var username = request.Username?.Trim();
        var fullName = request.FullName?.Trim();

        if (string.IsNullOrEmpty(username) || !UsernamePattern().IsMatch(username))
            return Fail(ErrorKind.Invalid,
                "Username must be 3 to 50 characters: letters, digits, dot, dash or underscore.", "Username");
        if (string.IsNullOrEmpty(fullName))
            return Fail(ErrorKind.Invalid, "Full name is required.", "FullName");
        if (fullName.Length > 100)
            return Fail(ErrorKind.Invalid, "Full name cannot be longer than 100 characters.", "FullName");

        var passwordError = CheckPassword(request.Password);
        if (passwordError != null)
            return Fail(ErrorKind.Invalid, passwordError, "Password");

        if (request.Role is null || !Enum.IsDefined(request.Role.Value))
            return Fail(ErrorKind.Invalid, "Please choose a role.", "Role");

        // Usernames are unique regardless of letter case.
        var lowered = username.ToLower();
        if (await _db.Users.AnyAsync(u => u.Username.ToLower() == lowered, ct))
            return Fail(ErrorKind.Conflict, "That username is already taken.");

        var user = new User
        {
            Username = username,
            FullName = fullName,
            PasswordHash = PasswordHasher.Hash(request.Password!),
            Role = request.Role.Value,
            IsActive = true,
            CreatedAt = Now
        };
        _db.Users.Add(user);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "User created: " + username + " (" + user.Role + ")",
            CreatedAt = Now
        });

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Unique index on Username: someone created the same name a moment ago.
            return Fail(ErrorKind.Conflict, "That username is already taken.");
        }

        return ServiceResult<UserAdminDto>.Ok(ToDto(user));
    }

    public async Task<ServiceResult<UserAdminDto>> ChangeRoleAsync(
        int adminId, int userId, ChangeRoleRequest request, CancellationToken ct = default)
    {
        if (request.Role is null || !Enum.IsDefined(request.Role.Value))
            return Fail(ErrorKind.Invalid, "Please choose a role.", "Role");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return Fail(ErrorKind.NotFound, "User not found.");

        if (user.UserId == adminId)
            return Fail(ErrorKind.Conflict, "You cannot change your own role.");

        if (user.Role == request.Role.Value)
            return Fail(ErrorKind.Conflict, user.Username + " is already " + user.Role + ".");

        var old = user.Role;
        user.Role = request.Role.Value;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "Role changed: " + user.Username + " " + old + " -> " + user.Role,
            CreatedAt = Now
        });
        // The old role may still be inside a refresh token or a live access token; refresh tokens
        // are revoked here, and access tokens stop working because the API checks the role on every request.
        await RevokeRefreshTokensAsync(user.UserId, ct);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<UserAdminDto>.Ok(ToDto(user));
    }

    public async Task<ServiceResult<UserAdminDto>> SetActiveAsync(
        int adminId, int userId, bool active, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return Fail(ErrorKind.NotFound, "User not found.");

        if (user.UserId == adminId)
            return Fail(ErrorKind.Conflict, "You cannot deactivate your own account.");

        if (user.IsActive == active)
            return Fail(ErrorKind.Conflict, user.Username + " is already " + (active ? "active." : "deactivated."));

        user.IsActive = active;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = adminId,
            Action = "User " + (active ? "activated" : "deactivated") + ": " + user.Username,
            CreatedAt = Now
        });
        if (!active)
            await RevokeRefreshTokensAsync(user.UserId, ct);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<UserAdminDto>.Ok(ToDto(user));
    }

    public async Task<PagedResult<AuditLogDto>> ListAuditLogsAsync(
        int? userId, string? batchId, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (userId != null)
            query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrWhiteSpace(batchId))
        {
            var id = batchId.Trim();
            query = query.Where(a => a.BatchId == id);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.LogId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.User != null ? a.User.Username : null,
                a.Action, a.BatchId, a.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<AuditLogDto>(items, page, pageSize, total);
    }

    // ---------- helpers ----------

    // At least 8 characters with a letter and a digit. Returns an error message, or null when fine.
    public static string? CheckPassword(string? password)
    {
        if (string.IsNullOrEmpty(password))
            return "Password is required.";
        if (password.Length < 8)
            return "Password must be at least 8 characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Password must contain at least one letter and one digit.";
        return null;
    }

    private async Task RevokeRefreshTokensAsync(int userId, CancellationToken ct)
    {
        var live = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in live)
            token.RevokedAt = Now;
    }

    private static UserAdminDto ToDto(User u) => new(u.UserId, u.Username, u.FullName, u.Role, u.IsActive, u.CreatedAt);

    private static ServiceResult<UserAdminDto> Fail(ErrorKind kind, string error, string? field = null) =>
        ServiceResult<UserAdminDto>.Fail(kind, error, field);
}
