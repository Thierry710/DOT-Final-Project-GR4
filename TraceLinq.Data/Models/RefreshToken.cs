using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

public class RefreshToken
{
    public int TokenId { get; set; }

    public int UserId { get; set; }

    [Required, MaxLength(200)]
    public string TokenHash { get; set; } = null!;

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public User User { get; set; } = null!;
}
