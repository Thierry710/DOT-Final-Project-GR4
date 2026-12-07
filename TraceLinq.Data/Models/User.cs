using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

public class User
{
    public int UserId { get; set; }

    [Required, MaxLength(50)]
    public string Username { get; set; } = null!;

    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = null!;

    [Required, MaxLength(100)]
    public string FullName { get; set; } = null!;

    public UserRole Role { get; set; }

    public bool IsActive { get; set; } = true;

    // Encrypted at rest by the application before being persisted; never stored in plain text.
    [MaxLength(500)]
    public string? TwoFactorSecret { get; set; }

    // Set once the user verifies their first code. A non-null TwoFactorSecret alone means
    // enrolment started, not that 2FA is required at login.
    public bool TwoFactorEnabled { get; set; } = false;

    // Set when an admin creates the account or resets its password: the account's current
    // password is one only the admin and the holder are meant to know about briefly, so the
    // holder must replace it with one of their own before using anything else.
    public bool MustChangePassword { get; set; } = false;

    public int FailedLoginAttempts { get; set; } = 0;

    public DateTime? LockoutEnd { get; set; }

    public DateTime CreatedAt { get; set; }

    public ICollection<Batch> Batches { get; set; } = new List<Batch>();
    public ICollection<QualityCheck> QualityChecks { get; set; } = new List<QualityCheck>();
    public ICollection<WarehouseStorage> WarehouseStorages { get; set; } = new List<WarehouseStorage>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
    public ICollection<StageEvent> StageEvents { get; set; } = new List<StageEvent>();
    public ICollection<Document> UploadedDocuments { get; set; } = new List<Document>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}
