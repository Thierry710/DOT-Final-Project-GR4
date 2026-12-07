using System.ComponentModel.DataAnnotations;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.DTOs;

/// <summary>Body of <c>POST /api/users</c>.</summary>
public class CreateUserRequest
{
    /// <summary>3 to 50 characters: letters, digits, dot, dash or underscore. Must be unique.</summary>
    [Required, StringLength(50)]
    public string? Username { get; set; }

    [Required, StringLength(100)]
    public string? FullName { get; set; }

    /// <summary>At least 8 characters, with at least one letter and one digit.</summary>
    [Required, StringLength(200)]
    public string? Password { get; set; }

    /// <summary>Admin, Producer, Inspector, Warehouse or Client.</summary>
    [Required]
    public UserRole? Role { get; set; }
}

/// <summary>Body of <c>PUT /api/users/{id}/role</c>.</summary>
public class ChangeRoleRequest
{
    [Required]
    public UserRole? Role { get; set; }
}

/// <summary>An account as an admin sees it. Never includes the password hash or 2FA secret.</summary>
public record UserAdminDto(int UserId, string Username, string FullName, UserRole Role, bool IsActive, bool IsLocked,
    DateTime CreatedAt, bool MustChangePassword, bool TwoFactorEnabled);

/// <summary>
/// Returned once, right after <c>POST /api/users/{id}/reset-password</c>. Share it with the
/// account holder in person or over a secure channel: the server never stores or shows it again.
/// </summary>
public record ResetPasswordResponse(string TemporaryPassword);

/// <summary>One entry of the security and admin trail.</summary>
public record AuditLogDto(int LogId, int? UserId, string? UserName, string Action, string? BatchId, DateTime CreatedAt);
