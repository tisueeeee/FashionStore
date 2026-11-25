using System.Security.Cryptography;
using System.Text;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

public interface ISecurityTokenService
{
    /// <summary>Generates a cryptographically secure token/OTP, hashes it, and stores it in the database.</summary>
    Task<(string RawToken, UserSecurityToken Record)> GenerateTokenAsync(
        int userId,
        SecurityTokenType tokenType,
        string? purpose,
        TimeSpan lifetime,
        int digitLength = 6,
        string? ipAddress = null,
        string? userAgent = null);

    /// <summary>Generates a batch of single-use backup recovery codes for MFA, hashes each, and stores them in the database.</summary>
    Task<List<string>> GenerateRecoveryCodesAsync(int userId, int count = 5);

    /// <summary>Returns the number of active, unconsumed recovery codes for the user.</summary>
    Task<int> CountActiveRecoveryCodesAsync(int userId);

    /// <summary>Validates an incoming token against its stored cryptographic hash, tracking attempts and consuming it on success.</summary>
    Task<(bool Success, string? Error)> ValidateAndConsumeTokenAsync(
        int userId,
        SecurityTokenType tokenType,
        string rawToken,
        string? purpose = null);

    /// <summary>Revokes all active tokens of a specific type (or all types) for a user (e.g. after password reset or logout from all devices).</summary>
    Task RevokeUserTokensAsync(int userId, SecurityTokenType? tokenType = null);

    /// <summary>Removes expired and consumed tokens past retention period.</summary>
    Task<int> CleanExpiredTokensAsync(TimeSpan? retention = null);
}

public class SecurityTokenService : ISecurityTokenService
{
    private readonly AppDbContext _db;
    private readonly ILogger<SecurityTokenService> _logger;

    public SecurityTokenService(AppDbContext db, ILogger<SecurityTokenService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<(string RawToken, UserSecurityToken Record)> GenerateTokenAsync(
        int userId,
        SecurityTokenType tokenType,
        string? purpose,
        TimeSpan lifetime,
        int digitLength = 6,
        string? ipAddress = null,
        string? userAgent = null)
    {
        // For OTP (SMS/Email), generate numeric code; for recovery codes or keys, generate base64/hex token
        string rawToken;
        if (tokenType is SecurityTokenType.MfaEmailOtp or SecurityTokenType.MfaSmsOtp)
        {
            var min = (int)Math.Pow(10, digitLength - 1);
            var max = (int)Math.Pow(10, digitLength) - 1;
            rawToken = RandomNumberGenerator.GetInt32(min, max + 1).ToString();
        }
        else
        {
            var bytes = new byte[32];
            RandomNumberGenerator.Fill(bytes);
            rawToken = Convert.ToHexString(bytes).ToLowerInvariant();
        }

        var tokenHash = HashToken(rawToken);
        var now = DateTime.UtcNow;

        // Invalidate previous unconsumed OTPs of the same type for this user & purpose
        var previousTokens = await _db.UserSecurityTokens
            .Where(t => t.UserId == userId && t.TokenType == tokenType && t.Purpose == purpose && !t.IsRevoked && t.ConsumedAt == null)
            .ToListAsync();

        foreach (var prev in previousTokens)
            prev.IsRevoked = true;

        var tokenRecord = new UserSecurityToken
        {
            UserId = userId,
            TokenType = tokenType,
            TokenHash = tokenHash,
            Purpose = purpose,
            ExpiresAt = now.Add(lifetime),
            CreatedByIp = ipAddress,
            UserAgent = userAgent != null && userAgent.Length > 500 ? userAgent[..500] : userAgent,
            CreatedAt = now
        };

        _db.UserSecurityTokens.Add(tokenRecord);
        await _db.SaveChangesAsync();

        return (rawToken, tokenRecord);
    }

    public async Task<List<string>> GenerateRecoveryCodesAsync(int userId, int count = 5)
    {
        // Invalidate previous active recovery codes
        await _db.UserSecurityTokens
            .Where(t => t.UserId == userId && t.TokenType == SecurityTokenType.MfaRecoveryCode && !t.IsRevoked && t.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true));

        var codes = new List<string>();
        var now = DateTime.UtcNow;

        for (var i = 0; i < count; i++)
        {
            var bytes = new byte[6];
            RandomNumberGenerator.Fill(bytes);
            var hex = Convert.ToHexString(bytes).ToUpperInvariant();
            var formattedCode = $"{hex[..5]}-{hex[5..10]}";
            codes.Add(formattedCode);

            _db.UserSecurityTokens.Add(new UserSecurityToken
            {
                UserId = userId,
                TokenType = SecurityTokenType.MfaRecoveryCode,
                TokenHash = HashToken(formattedCode),
                Purpose = "RecoveryCode",
                ExpiresAt = now.AddYears(2),
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync();
        return codes;
    }

    public async Task<int> CountActiveRecoveryCodesAsync(int userId)
    {
        return await _db.UserSecurityTokens
            .CountAsync(t => t.UserId == userId && t.TokenType == SecurityTokenType.MfaRecoveryCode && !t.IsRevoked && t.ConsumedAt == null && t.ExpiresAt > DateTime.UtcNow);
    }

    public async Task<(bool Success, string? Error)> ValidateAndConsumeTokenAsync(
        int userId,
        SecurityTokenType tokenType,
        string rawToken,
        string? purpose = null)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return (false, "Verification code cannot be empty.");

        var cleanedToken = rawToken.Trim().ToUpperInvariant();
        var inputHash = HashToken(cleanedToken);
        var now = DateTime.UtcNow;

        // For recovery codes (multiple active codes simultaneously), match directly by hash
        if (tokenType == SecurityTokenType.MfaRecoveryCode)
        {
            var recoveryRecord = await _db.UserSecurityTokens
                .Where(t => t.UserId == userId && t.TokenType == tokenType && !t.IsRevoked && t.ConsumedAt == null)
                .FirstOrDefaultAsync(t => t.TokenHash == inputHash);

            if (recoveryRecord == null)
                return (false, "Invalid backup recovery code.");

            if (recoveryRecord.ExpiresAt < now)
            {
                recoveryRecord.IsRevoked = true;
                await _db.SaveChangesAsync();
                return (false, "That backup recovery code has expired.");
            }

            recoveryRecord.ConsumedAt = now;
            await _db.SaveChangesAsync();
            return (true, null);
        }

        // For OTP (SMS/Email OTP), query the active token for this purpose
        var tokenRecord = await _db.UserSecurityTokens
            .Where(t => t.UserId == userId && t.TokenType == tokenType && !t.IsRevoked && t.ConsumedAt == null)
            .Where(t => purpose == null || t.Purpose == purpose)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();

        if (tokenRecord == null)
            return (false, "No active verification token was found.");

        if (tokenRecord.ExpiresAt < now)
        {
            tokenRecord.IsRevoked = true;
            await _db.SaveChangesAsync();
            return (false, "Verification code has expired. Please request a new one.");
        }

        if (tokenRecord.FailedAttempts >= tokenRecord.MaxAttempts)
        {
            tokenRecord.IsRevoked = true;
            await _db.SaveChangesAsync();
            return (false, "Too many failed attempts. This code is locked. Please request a new one.");
        }

        // Constant time comparison to prevent timing attacks
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(tokenRecord.TokenHash),
                Encoding.UTF8.GetBytes(inputHash)))
        {
            tokenRecord.FailedAttempts++;
            if (tokenRecord.FailedAttempts >= tokenRecord.MaxAttempts)
                tokenRecord.IsRevoked = true;

            await _db.SaveChangesAsync();
            var remaining = tokenRecord.MaxAttempts - tokenRecord.FailedAttempts;
            return (false, remaining > 0
                ? $"Invalid verification code. {remaining} attempt(s) remaining."
                : "Too many failed attempts. This code is locked. Please request a new one.");
        }

        // Successfully verified: consume token
        tokenRecord.ConsumedAt = now;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task RevokeUserTokensAsync(int userId, SecurityTokenType? tokenType = null)
    {
        var query = _db.UserSecurityTokens.Where(t => t.UserId == userId && !t.IsRevoked && t.ConsumedAt == null);
        if (tokenType.HasValue) query = query.Where(t => t.TokenType == tokenType.Value);

        await query.ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true));
    }

    public async Task<int> CleanExpiredTokensAsync(TimeSpan? retention = null)
    {
        var cutoff = DateTime.UtcNow.Subtract(retention ?? TimeSpan.FromDays(30));
        return await _db.UserSecurityTokens
            .Where(t => (t.ExpiresAt < cutoff && t.ConsumedAt != null) || t.ExpiresAt < cutoff.AddDays(-7))
            .ExecuteDeleteAsync();
    }

    private static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

