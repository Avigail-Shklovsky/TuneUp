using TuneUp.Application.Integrations.Spotify;
using TuneUp.Application.Music;
using TuneUp.Domain.Music;

namespace TuneUp.IntegrationTests.Infrastructure;

/// <summary>Stands in for accounts.spotify.com: accepts "good-code" and returns a fixed profile.</summary>
public sealed class FakeSpotifyAuth : ISpotifyAuthClient
{
    public bool IsConfigured => true;

    public string BuildAuthorizeUrl(string state, string codeChallenge) =>
        $"https://accounts.example/authorize?state={state}&code_challenge={codeChallenge}";

    public Task<SpotifyTokens?> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken = default) =>
        Task.FromResult(code == "good-code"
            ? new SpotifyTokens("access", "refresh", TimeSpan.FromHours(1), "user-top-read")
            : null);

    public Task<SpotifyProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken = default) =>
        Task.FromResult<SpotifyProfile?>(new("spotify-user-1", "Demo Bassist"));

    public Task<SpotifyTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        Task.FromResult<SpotifyTokens?>(new("access-2", null, TimeSpan.FromHours(1), "user-top-read"));
}

/// <summary>
/// Stands in for api.spotify.com with a small, fixed library.
/// Set <see cref="Gate"/> to hold syncs mid-flight (e.g. to test "already running").
/// </summary>
public sealed class FakeSpotifyApi : ISpotifyApiClient
{
    public static readonly ProviderArtist Muse = new("ar-muse", "Muse", "https://img/muse", ["alternative rock", "space rock"]);
    public static readonly ProviderArtist Rhcp = new("ar-rhcp", "Red Hot Chili Peppers", null, ["funk rock", "alternative rock"]);
    public static readonly ProviderArtist Queen = new("ar-queen", "Queen", null, null);

    private static ProviderArtist Credit(ProviderArtist a) => a with { Genres = null, ImageUrl = null };

    public static readonly ProviderTrack Hysteria = new("tr-hysteria", "Hysteria", 227000, false,
        new ProviderAlbum("al-absolution", "Absolution", "https://img/absolution", "2003-09-15"), [Credit(Muse)]);
    public static readonly ProviderTrack CantStop = new("tr-cantstop", "Can't Stop", 269000, false,
        new ProviderAlbum("al-bytheway", "By the Way", null, "2002"), [Credit(Rhcp)]);
    public static readonly ProviderTrack OneBites = new("tr-onebites", "Another One Bites the Dust", 215000, false,
        new ProviderAlbum("al-game", "The Game", null, "1980-06-30"), [Credit(Queen)]);

    public TaskCompletionSource? Gate { get; set; }
    public int ArtistLookups { get; private set; }

    /// <summary>Behave like Spotify for Development Mode apps since Feb 2026: artist objects have no "genres" field.</summary>
    public bool WithholdGenres { get; set; }

    /// <summary>Plays returned by recently-played; tests can add more between syncs.</summary>
    public List<ProviderPlay> Plays { get; } =
    [
        new(Hysteria, new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero)),
        new(CantStop, new DateTimeOffset(2026, 12, 1, 20, 5, 0, TimeSpan.Zero)),
    ];

    public async Task<IReadOnlyList<ProviderArtist>> GetTopArtistsAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate.Task.WaitAsync(cancellationToken);
        }

        IReadOnlyList<ProviderArtist> top = range == TopTimeRange.ShortTerm ? [Rhcp, Muse] : [Muse, Rhcp];
        return WithholdGenres ? top.Select(a => a with { Genres = null }).ToList() : top;
    }

    public Task<IReadOnlyList<ProviderTrack>> GetTopTracksAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProviderTrack>>([Hysteria, CantStop]);

    public Task<IReadOnlyList<ProviderSavedTrack>> GetSavedTracksAsync(string accessToken, int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProviderSavedTrack>>([new(OneBites, new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero))]);

    public Task<IReadOnlyList<ProviderPlay>> GetRecentlyPlayedAsync(string accessToken, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProviderPlay>>(Plays.ToList());

    public Task<IReadOnlyList<ProviderPlaylist>> GetPlaylistsAsync(string accessToken, string spotifyUserId, int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProviderPlaylist>>(
        [
            new("pl-mine", "Bass practice", null, OwnedOrCollaborative: true, TrackCount: 2),
            new("pl-followed", "Someone else's mix", null, OwnedOrCollaborative: false, TrackCount: 40),
        ]);

    public Task<IReadOnlyList<ProviderTrack>> GetPlaylistTracksAsync(string accessToken, string playlistId, int max, CancellationToken cancellationToken = default) =>
        playlistId == "pl-mine"
            ? Task.FromResult<IReadOnlyList<ProviderTrack>>([OneBites, CantStop])
            : throw new InvalidOperationException("Contents of followed playlists must not be requested.");

    public Task<ProviderArtist?> GetArtistAsync(string accessToken, string artistId, CancellationToken cancellationToken = default)
    {
        ArtistLookups++;
        return Task.FromResult<ProviderArtist?>(artistId == Queen.ExternalId ? Queen with { Genres = ["classic rock", "glam rock"] } : null);
    }
}
