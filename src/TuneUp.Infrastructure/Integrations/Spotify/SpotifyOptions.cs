namespace TuneUp.Infrastructure.Integrations.Spotify;

public sealed class SpotifyOptions
{
    public const string SectionName = "Spotify";

    /// <summary>From the Spotify Developer Dashboard. Not secret, but kept in user-secrets next to the secret.</summary>
    public string? ClientId { get; init; }

    /// <summary>Secret. Development: user-secrets (scripts/setup-dev-secrets.ps1). Production: environment / secret store.</summary>
    public string? ClientSecret { get; init; }

    /// <summary>
    /// Must exactly match a Redirect URI registered on the Spotify app.
    /// Spotify rejects "localhost": use the loopback IP (http://127.0.0.1:PORT/...) in development.
    /// </summary>
    public string? RedirectUri { get; init; }

    /// <summary>
    /// Read-only scopes for profile building. Note: since Feb 2026, Development Mode apps get no email or country from /me.
    /// </summary>
    public string Scopes { get; init; } =
        "user-top-read user-read-recently-played user-library-read playlist-read-private playlist-read-collaborative";

    public Uri AccountsBaseUrl { get; init; } = new("https://accounts.spotify.com/");
    public Uri ApiBaseUrl { get; init; } = new("https://api.spotify.com/v1/");

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && Uri.TryCreate(RedirectUri, UriKind.Absolute, out _);
}
