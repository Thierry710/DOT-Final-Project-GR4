using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Api.DTOs;

/// <summary>Credentials sent to <c>POST /api/auth/login</c>.</summary>
public class LoginRequest
{
    /// <summary>The account username.</summary>
    [Required, StringLength(50)]
    public string Username { get; set; } = "";

    /// <summary>The account password.</summary>
    [Required, StringLength(200)]
    public string Password { get; set; } = "";
}

/// <summary>The signed-in user, as the client sees them.</summary>
public record UserDto(int UserId, string Username, string FullName, string Role);

/// <summary>Returned after a successful login.</summary>
/// <param name="AccessToken">Signed JWT to send as <c>Authorization: Bearer ...</c>.</param>
/// <param name="ExpiresAt">When the access token stops being valid (UTC).</param>
/// <param name="User">The signed-in user.</param>
public record LoginResponse(string AccessToken, DateTime ExpiresAt, UserDto User);

/// <summary>Body of <c>POST /api/auth/change-password</c>.</summary>
public class ChangePasswordRequest
{
    [Required, StringLength(200)]
    public string? CurrentPassword { get; set; }

    /// <summary>At least 8 characters, with at least one letter and one digit.</summary>
    [Required, StringLength(200)]
    public string? NewPassword { get; set; }
}
