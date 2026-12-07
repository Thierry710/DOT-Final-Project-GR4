using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

/// <summary>
/// A single-use, short-lived ticket issued after a correct username/password for an account that
/// has two-factor enabled, and redeemed with a TOTP code at <c>POST /api/auth/login/2fa</c>.
/// Deleted on first use (success or failure) or once expired.
/// </summary>
public class MfaChallenge
{
    public int ChallengeId { get; set; }

    public int UserId { get; set; }

    [Required, MaxLength(200)]
    public string TokenHash { get; set; } = null!;

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public User User { get; set; } = null!;
}
