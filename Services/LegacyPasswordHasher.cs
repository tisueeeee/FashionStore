using FashionStore.Models.Entities;
using Microsoft.AspNetCore.Identity;

namespace FashionStore.Services;

/// <summary>
/// New passwords use ASP.NET Identity's PBKDF2 hasher. Hashes imported from the old PHP site
/// (bcrypt: $2y$...) are still accepted; after the first successful login Identity re-hashes
/// the password with PBKDF2 automatically (SuccessRehashNeeded), so nobody has to reset a password.
/// </summary>
public class LegacyPasswordHasher : IPasswordHasher<ApplicationUser>
{
    private readonly PasswordHasher<ApplicationUser> _inner = new();

    public string HashPassword(ApplicationUser user, string password) => _inner.HashPassword(user, password);

    public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
    {
        if (!IsBcrypt(hashedPassword))
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);

        // PHP writes $2y$; BCrypt.Net understands the equivalent $2a$.
        var normalized = hashedPassword.StartsWith("$2y$") ? "$2a$" + hashedPassword[4..] : hashedPassword;
        try
        {
            return BCrypt.Net.BCrypt.Verify(providedPassword, normalized)
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
        }
        catch (Exception)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    private static bool IsBcrypt(string h) =>
        h.StartsWith("$2y$") || h.StartsWith("$2a$") || h.StartsWith("$2b$");
}
