using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Enums;

namespace FashionStore.Models.Entities;

/// <summary>
/// Persists cryptographic tokens and one-time passwords for security processes
/// including MFA (email/SMS OTP, authenticator secret, backup codes), password reset, and device authorization.
/// Plaintext tokens are NEVER stored; only cryptographically hashed representations (e.g., SHA-256) are kept.
/// </summary>
public class UserSecurityToken
{
    public long Id { get; set; }

    public int UserId { get; set; }

    public SecurityTokenType TokenType { get; set; }

    /// <summary>Cryptographic hash (e.g. SHA-256) of the token or OTP code.</summary>
    [Required, MaxLength(128)]
    public string TokenHash { get; set; } = "";

    /// <summary>Optional context or purpose (e.g., "LoginVerification", "EnableMfa", "PasswordReset").</summary>
    [MaxLength(100)]
    public string? Purpose { get; set; }

    /// <summary>Timestamp after which this token is invalid.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>Timestamp when the token was successfully verified and used.</summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>Explicitly revoked (e.g., user logged out from all devices, or token cancelled).</summary>
    public bool IsRevoked { get; set; }

    /// <summary>Tracks failed verification attempts to defend against brute force guessing.</summary>
    public int FailedAttempts { get; set; }

    /// <summary>Max failed attempts before the token is permanently locked.</summary>
    public int MaxAttempts { get; set; } = 5;

    [MaxLength(64)]
    public string? CreatedByIp { get; set; }

    [MaxLength(500)]
    public string? UserAgent { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;

    public bool IsValid => !IsRevoked && ConsumedAt == null && DateTime.UtcNow <= ExpiresAt && FailedAttempts < MaxAttempts;
}

