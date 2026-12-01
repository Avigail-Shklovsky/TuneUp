using TuneUp.Application.Music;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Music;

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

    /// <summary>New access token from a refresh token. Null if Spotify refuses (e.g. the user removed TuneUp's access).</summary>
    Task<SpotifyTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
}

/// <summary>
/// Read access to a user's Spotify library, mapped to provider-neutral models.
/// Throws <see cref="SpotifyApiException"/> when Spotify keeps failing after retries.
/// </summary>
public interface ISpotifyApiClient
{
    Task<IReadOnlyList<ProviderArtist>> GetTopArtistsAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderTrack>> GetTopTracksAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderSavedTrack>> GetSavedTracksAsync(string accessToken, int max, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderPlay>> GetRecentlyPlayedAsync(string accessToken, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderPlaylist>> GetPlaylistsAsync(string accessToken, string spotifyUserId, int max, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderTrack>> GetPlaylistTracksAsync(string accessToken, string playlistId, int max, CancellationToken cancellationToken = default);

    /// <summary>Full artist (with genres). One request per artist: Spotify removed bulk lookups for Development Mode apps.</summary>
    Task<ProviderArtist?> GetArtistAsync(string accessToken, string artistId, CancellationToken cancellationToken = default);
}

public sealed class SpotifyApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>401/403: the token is bad or the user isn't allowed (e.g. not on the Development Mode allowlist).</summary>
    public bool IsAuthorizationProblem => StatusCode is 401 or 403;
}

public interface IExternalAccountRepository
{
    Task<ExternalAccount?> GetAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default);

    void Add(ExternalAccount account);

    void Remove(ExternalAccount account);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
