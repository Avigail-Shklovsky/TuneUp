using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using TuneUp.Application.Common;

namespace TuneUp.Infrastructure.Security;

/// <summary>
/// <see cref="IDataSealer"/> on top of ASP.NET Core Data Protection (AES-256-CBC + HMACSHA256, rotating keys).
/// Each purpose gets its own derived key, so values sealed for one purpose can't be opened as another.
/// </summary>
public sealed class DataSealer(IDataProtectionProvider provider) : IDataSealer
{
    public string Seal(string purpose, string plaintext, TimeSpan? lifetime = null)
    {
        var protector = provider.CreateProtector(purpose);
        return lifetime is { } ttl
            ? protector.ToTimeLimitedDataProtector().Protect(plaintext, ttl)
            : protector.Protect(plaintext);
    }

    public bool TryUnseal(string purpose, string sealedValue, out string plaintext)
    {
        var protector = provider.CreateProtector(purpose);
        try
        {
            // Time-limited payloads carry their expiry; try that format first, then plain.
            plaintext = protector.ToTimeLimitedDataProtector().Unprotect(sealedValue, out _);
            return true;
        }
        catch (CryptographicException)
        {
        }

        try
        {
            plaintext = protector.Unprotect(sealedValue);
            return true;
        }
        catch (CryptographicException)
        {
            plaintext = string.Empty;
            return false;
        }
    }
}
