using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Api.Services;

public interface ITwoFactorService
{
    /// <summary>
    /// Starts (or restarts) enrolment: generates a new secret, stores it encrypted, and returns it
    /// for the QR code / manual entry. Two-factor stays off until <see cref="EnableAsync"/> confirms
    /// a code against this secret.
    /// </summary>
    Task<ServiceResult<TwoFactorSetupDto>> SetupAsync(int userId, CancellationToken ct = default);

    /// <summary>Confirms enrolment: turns two-factor on once a valid code proves the secret was scanned correctly.</summary>
    Task<ServiceResult<bool>> EnableAsync(int userId, string? code, CancellationToken ct = default);

    /// <summary>Turns two-factor off. Requires the current password, not a code, so a lost device cannot lock someone out.</summary>
    Task<ServiceResult<bool>> DisableAsync(int userId, string? password, CancellationToken ct = default);
}

public class TwoFactorService : ITwoFactorService
{
    private const string Issuer = "TraceLinq";

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;
    private readonly ITwoFactorSecretProtector _protector;

    public TwoFactorService(AppDbContext db, TimeProvider time, ITwoFactorSecretProtector protector)
    {
        _db = db;
        _time = time;
        _protector = protector;
    }

    public async Task<ServiceResult<TwoFactorSetupDto>> SetupAsync(int userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return ServiceResult<TwoFactorSetupDto>.Fail(ErrorKind.NotFound, "User not found.");

        // Overwrites any secret left over from an earlier, never-confirmed attempt.
        var secret = Totp.GenerateSecret();
        user.TwoFactorSecret = _protector.Protect(secret);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<TwoFactorSetupDto>.Ok(new TwoFactorSetupDto(secret, Totp.BuildUri(Issuer, user.Username, secret)));
    }

    public async Task<ServiceResult<bool>> EnableAsync(int userId, string? code, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return ServiceResult<bool>.Fail(ErrorKind.NotFound, "User not found.");
        if (string.IsNullOrEmpty(user.TwoFactorSecret))
            return ServiceResult<bool>.Fail(ErrorKind.Conflict, "Start setup first.");

        if (!Totp.Verify(_protector.Unprotect(user.TwoFactorSecret), code, _time.GetUtcNow()))
            return ServiceResult<bool>.Fail(ErrorKind.Invalid, "That code is wrong or has expired.", "Code");

        user.TwoFactorEnabled = true;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Two-factor authentication enabled",
            CreatedAt = _time.GetUtcNow().DateTime
        });
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<bool>> DisableAsync(int userId, string? password, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user is null)
            return ServiceResult<bool>.Fail(ErrorKind.NotFound, "User not found.");
        if (!PasswordHasher.Verify(password ?? "", user.PasswordHash))
            return ServiceResult<bool>.Fail(ErrorKind.Invalid, "Your password is wrong.", "Password");

        user.TwoFactorEnabled = false;
        user.TwoFactorSecret = null;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Two-factor authentication disabled",
            CreatedAt = _time.GetUtcNow().DateTime
        });
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Ok(true);
    }
}
