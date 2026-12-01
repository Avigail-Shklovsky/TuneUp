using TuneUp.Domain.Music;

namespace TuneUp.Application.Music;

// Provider-neutral shapes of what a music service returns. The Spotify client maps its JSON into these,
// and the library writer maps these into catalog entities. Nothing past this point knows about Spotify.

public sealed record ProviderArtist(string ExternalId, string Name, string? ImageUrl, IReadOnlyList<string>? Genres);

public sealed record ProviderAlbum(string ExternalId, string Name, string? ImageUrl, string? ReleaseDate);

public sealed record ProviderTrack(
    string ExternalId,
    string Name,
    int DurationMs,
    bool Explicit,
    ProviderAlbum? Album,
    IReadOnlyList<ProviderArtist> Artists);

public sealed record ProviderSavedTrack(ProviderTrack Track, DateTimeOffset SavedAt);

public sealed record ProviderPlay(ProviderTrack Track, DateTimeOffset PlayedAt);

public sealed record ProviderPlaylist(
    string ExternalId,
    string Name,
    string? ImageUrl,
    bool OwnedOrCollaborative,
    int TrackCount);

public sealed record PlaylistWithTracks(ProviderPlaylist Playlist, IReadOnlyList<ProviderTrack> Tracks);

/// <summary>Everything one sync pulled from the provider.</summary>
public sealed class ProviderLibrary
{
    public Dictionary<TopTimeRange, IReadOnlyList<ProviderArtist>> TopArtists { get; } = [];
    public Dictionary<TopTimeRange, IReadOnlyList<ProviderTrack>> TopTracks { get; } = [];
    public List<ProviderSavedTrack> SavedTracks { get; } = [];
    public List<ProviderPlay> RecentPlays { get; } = [];
    public List<PlaylistWithTracks> Playlists { get; } = [];

    public IEnumerable<ProviderTrack> AllTracks =>
        TopTracks.Values.SelectMany(t => t)
            .Concat(SavedTracks.Select(s => s.Track))
            .Concat(RecentPlays.Select(p => p.Track))
            .Concat(Playlists.SelectMany(p => p.Tracks));
}

/// <summary>Writes provider data into the catalog and the user's listening tables. Implemented with EF Core.</summary>
public interface IMusicLibraryWriter
{
    /// <summary>Creates or updates artists. Genres are only replaced when the provider sent them (non-null).</summary>
    Task<IReadOnlyDictionary<string, Guid>> UpsertArtistsAsync(IEnumerable<ProviderArtist> artists, CancellationToken cancellationToken = default);

    /// <summary>Creates or updates tracks with their albums and artists. Returns external id → catalog id.</summary>
    Task<IReadOnlyDictionary<string, Guid>> UpsertTracksAsync(IEnumerable<ProviderTrack> tracks, CancellationToken cancellationToken = default);

    /// <summary>External ids of artists whose genres were never fetched, most-referenced by this user first.</summary>
    Task<IReadOnlyList<string>> GetArtistsMissingGenresAsync(Guid userId, int limit, CancellationToken cancellationToken = default);

    Task ReplaceTopArtistsAsync(Guid userId, TopTimeRange range, DateOnly date, IReadOnlyList<Guid> artistIdsByRank, CancellationToken cancellationToken = default);

    Task ReplaceTopTracksAsync(Guid userId, TopTimeRange range, DateOnly date, IReadOnlyList<Guid> trackIdsByRank, CancellationToken cancellationToken = default);

    Task ReplaceSavedTracksAsync(Guid userId, IReadOnlyList<(Guid TrackId, DateTimeOffset SavedAt)> saved, CancellationToken cancellationToken = default);

    Task ReplacePlaylistsAsync(Guid userId, IReadOnlyList<(ProviderPlaylist Playlist, IReadOnlyList<Guid> TrackIds)> playlists, CancellationToken cancellationToken = default);

    /// <summary>Adds plays not seen before. Returns how many were new.</summary>
    Task<int> AddPlaysAsync(Guid userId, IReadOnlyList<(Guid TrackId, DateTimeOffset PlayedAt)> plays, CancellationToken cancellationToken = default);
}
