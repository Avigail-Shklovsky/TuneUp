namespace TuneUp.Domain.Integrations;

/// <summary>
/// A user's connection to an external music service (e.g. their Spotify account).
/// Tokens are stored encrypted; this entity only ever holds the ciphertext.
/// </summary>
public class ExternalAccount
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public MusicProvider Provider { get; private set; }

    /// <summary>The user's id at the provider (Spotify user id).</summary>
    public string ExternalUserId { get; private set; } = null!;

    public string? ExternalDisplayName { get; private set; }

    public string AccessTokenEncrypted { get; private set; } = null!;
    public string RefreshTokenEncrypted { get; private set; } = null!;
    public DateTimeOffset TokenExpiresAt { get; private set; }

    /// <summary>Space-separated OAuth scopes the user granted.</summary>
    public string Scopes { get; private set; } = null!;

    public DateTimeOffset ConnectedAt { get; private set; }
    public DateTimeOffset? LastSyncAt { get; private set; }

    // Required by EF Core.
    private ExternalAccount() { }

    public static ExternalAccount Connect(
        Guid userId,
        MusicProvider provider,
        string externalUserId,
        string? externalDisplayName,
        string accessTokenEncrypted,
        string refreshTokenEncrypted,
        DateTimeOffset tokenExpiresAt,
        string scopes,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            Provider = provider,
            ExternalUserId = externalUserId,
            ExternalDisplayName = externalDisplayName,
            AccessTokenEncrypted = accessTokenEncrypted,
            RefreshTokenEncrypted = refreshTokenEncrypted,
            TokenExpiresAt = tokenExpiresAt,
            Scopes = scopes,
            ConnectedAt = now,
        };

    /// <summary>Re-connecting (e.g. after the user revoked access) replaces the tokens and identity.</summary>
    public void Reconnect(
        string externalUserId,
        string? externalDisplayName,
        string accessTokenEncrypted,
        string refreshTokenEncrypted,
        DateTimeOffset tokenExpiresAt,
        string scopes,
        DateTimeOffset now)
    {
        ExternalUserId = externalUserId;
        ExternalDisplayName = externalDisplayName;
        UpdateTokens(accessTokenEncrypted, refreshTokenEncrypted, tokenExpiresAt);
        Scopes = scopes;
        ConnectedAt = now;
    }

    /// <summary>After a token refresh. The provider may or may not issue a new refresh token.</summary>
    public void UpdateTokens(string accessTokenEncrypted, string? refreshTokenEncrypted, DateTimeOffset tokenExpiresAt)
    {
        AccessTokenEncrypted = accessTokenEncrypted;
        if (refreshTokenEncrypted is not null)
        {
            RefreshTokenEncrypted = refreshTokenEncrypted;
        }

        TokenExpiresAt = tokenExpiresAt;
    }

    public void MarkSynced(DateTimeOffset now) => LastSyncAt = now;
}
