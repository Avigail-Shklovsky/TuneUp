using TuneUp.Domain.Integrations;

namespace TuneUp.Application.Integrations.Spotify;

// What the Spotify connection logic needs from the outside world. Implemented in TuneUp.Infrastructure.

public sealed record SpotifyTokens(string AccessToken, string? RefreshToken, TimeSpan ExpiresIn, string Scope);

public sealed record SpotifyProfile(string Id, string? DisplayName);

public interface ISpotifyAuthClient
{
    /// <summary>False when ClientId / ClientSecret / RedirectUri aren't configured on this machine.</summary>
    bool IsConfigured { get; }

    /// <summary>Spotify's consent page URL for the authorization-code flow with PKCE.</summary>
    string BuildAuthorizeUrl(string state, string codeChallenge);

    /// <summary>Exchanges the one-time code from the callback for tokens. Null if Spotify rejects it.</summary>
    Task<SpotifyTokens?> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken = default);

    Task<SpotifyProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken = default);
}

public interface IExternalAccountRepository
{
    Task<ExternalAccount?> GetAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default);

    void Add(ExternalAccount account);

    void Remove(ExternalAccount account);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
