using TuneUp.Domain.Users;

namespace TuneUp.Application.Auth;

// These interfaces are what the auth logic needs from the outside world.
// They are implemented in TuneUp.Infrastructure, so Application never depends on EF Core or a JWT library.

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <param name="normalizedEmail">Email already normalized with <see cref="User.NormalizeEmail"/>.</param>
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    /// <summary>Adds the user and saves. Returns false if the email was taken concurrently.</summary>
    Task<bool> TryAddAsync(User user, CancellationToken cancellationToken = default);
}

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>
    /// Returns true if <paramref name="providedPassword"/> matches the hash.
    /// When <paramref name="passwordHash"/> is null (unknown user) it still does the same amount of work
    /// and returns false, so response times don't reveal which emails are registered.
    /// </summary>
    bool Verify(string? passwordHash, string providedPassword);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);

    TimeSpan RefreshTokenLifetime { get; }

    /// <summary>A new cryptographically random refresh token, to send to the client once.</summary>
    string GenerateRefreshToken();

    /// <summary>The value stored in the database. Deterministic, so a presented token can be looked up.</summary>
    string HashRefreshToken(string refreshToken);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task<List<RefreshToken>> GetActiveByFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken = default);

    void Add(RefreshToken token);

    /// <summary>
    /// Saves pending changes. Returns false if a token was changed by another request in the meantime
    /// (e.g. the same refresh token used twice at once).
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default);
}
