using Microsoft.AspNetCore.Identity;
using TuneUp.Application.Auth;

namespace TuneUp.Infrastructure.Auth;

/// <summary>
/// Wraps ASP.NET Core Identity's hasher (PBKDF2 with HMAC-SHA512, random salt, 100k iterations).
/// The hash string embeds its own format version, so the algorithm can be upgraded later
/// without breaking existing passwords.
/// </summary>
public sealed class PasswordHasher : IPasswordHasher
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object NoUser = new();

    // Verified against when the user doesn't exist, so that path costs the same as a real check.
    private static readonly Lazy<string> DummyHash = new(() => Hasher.HashPassword(NoUser, Guid.NewGuid().ToString()));

    public string Hash(string password) => Hasher.HashPassword(NoUser, password);

    public bool Verify(string? passwordHash, string providedPassword)
    {
        if (passwordHash is null)
        {
            Hasher.VerifyHashedPassword(NoUser, DummyHash.Value, providedPassword);
            return false;
        }

        var result = Hasher.VerifyHashedPassword(NoUser, passwordHash, providedPassword);
        return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
    }
}
