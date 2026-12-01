using System.ComponentModel.DataAnnotations;

namespace TuneUp.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = null!;

    [Required]
    public string Audience { get; init; } = null!;

    /// <summary>
    /// HMAC-SHA256 key, at least 32 characters. A secret: never commit it.
    /// Development: dotnet user-secrets. Production: environment variable Jwt__SigningKey or a secret store.
    /// </summary>
    [Required, MinLength(32)]
    public string SigningKey { get; init; } = null!;

    [Range(1, 1440)]
    public int AccessTokenLifetimeMinutes { get; init; } = 15;

    [Range(1, 90)]
    public int RefreshTokenLifetimeDays { get; init; } = 14;
}
