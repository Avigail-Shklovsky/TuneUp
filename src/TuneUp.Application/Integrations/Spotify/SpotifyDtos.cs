namespace TuneUp.Application.Integrations.Spotify;

public sealed record SpotifyStatusDto(
    bool Configured,
    bool Connected,
    string? SpotifyUserId,
    string? DisplayName,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastSyncAt);

/// <summary>
/// Result of starting the OAuth flow: where to send the browser, and the sealed flow state
/// the API keeps in a short-lived cookie until Spotify redirects back.
/// </summary>
public sealed record SpotifyAuthorizationStart(string AuthorizeUrl, string FlowState);
