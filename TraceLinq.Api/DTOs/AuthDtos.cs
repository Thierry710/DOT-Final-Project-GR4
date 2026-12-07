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
public record UserDto(int UserId, string Username, string FullName, string Role, bool MustChangePassword, bool TwoFactorEnabled);

/// <summary>
/// Returned after a successful login, or after a correct username/password for an account that
/// still needs a second factor. In the second case <see cref="AccessToken"/>, <see cref="ExpiresAt"/>
/// and <see cref="User"/> are null, <see cref="RequiresTwoFactor"/> is true, and <see cref="MfaToken"/>
/// is the ticket to send to <c>POST /api/auth/login/2fa</c> along with the code.
/// </summary>
/// <param name="AccessToken">Signed JWT to send as <c>Authorization: Bearer ...</c>.</param>
/// <param name="ExpiresAt">When the access token stops being valid (UTC).</param>
/// <param name="User">The signed-in user.</param>
/// <param name="RequiresTwoFactor">True when a second factor is still needed.</param>
/// <param name="MfaToken">Only set when <see cref="RequiresTwoFactor"/> is true.</param>
public record LoginResponse(
    string? AccessToken, DateTime? ExpiresAt, UserDto? User, bool RequiresTwoFactor = false, string? MfaToken = null);

/// <summary>Body of <c>POST /api/auth/login/2fa</c>: the ticket from the login response, plus the code.</summary>
public class TwoFactorLoginRequest
{
    [Required, StringLength(200)]
    public string? MfaToken { get; set; }

    [Required, StringLength(6, MinimumLength = 6)]
    public string? Code { get; set; }
}

/// <summary>Body of <c>POST /api/auth/2fa/enable</c>: the code from the authenticator app for the secret <c>2fa/setup</c> returned.</summary>
public class TwoFactorCodeRequest
{
    [Required, StringLength(6, MinimumLength = 6)]
    public string? Code { get; set; }
}

/// <summary>Body of <c>POST /api/auth/2fa/disable</c>.</summary>
public class TwoFactorDisableRequest
{
    [Required, StringLength(200)]
    public string? Password { get; set; }
}

/// <summary>Returned by <c>POST /api/auth/2fa/setup</c>: scan <see cref="OtpAuthUri"/> as a QR code,
/// or type <see cref="Secret"/> in by hand, then confirm with <c>2fa/enable</c>.</summary>
public record TwoFactorSetupDto(string Secret, string OtpAuthUri);

/// <summary>Body of <c>POST /api/auth/change-password</c>.</summary>
public class ChangePasswordRequest
{
    [Required, StringLength(200)]
    public string? CurrentPassword { get; set; }

    /// <summary>At least 8 characters, with at least one letter and one digit.</summary>
    [Required, StringLength(200)]
    public string? NewPassword { get; set; }
}
