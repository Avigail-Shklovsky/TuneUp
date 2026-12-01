using Microsoft.EntityFrameworkCore;
using TuneUp.Application.Music;
using TuneUp.Domain.Music;

namespace TuneUp.Infrastructure.Persistence.Music;

/// <summary>
/// EF Core implementation of <see cref="IMusicLibraryWriter"/>.
/// Catalog rows are matched by ExternalId and updated in place, so re-syncing never duplicates artists or tracks.
/// Syncs run one at a time (single background worker), which keeps the insert-if-missing logic race-free.
/// </summary>
public sealed class MusicLibraryWriter(TuneUpDbContext db, TimeProvider timeProvider) : IMusicLibraryWriter
{
    public async Task<IReadOnlyDictionary<string, Guid>> UpsertArtistsAsync(IEnumerable<ProviderArtist> artists, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        // The same artist can appear many times; prefer the copy that carries genres.
        var incoming = artists
            .GroupBy(a => a.ExternalId)
            .Select(g => g.FirstOrDefault(a => a.Genres is not null) ?? g.First())
            .ToList();
        if (incoming.Count == 0)
        {
            return new Dictionary<string, Guid>();
        }

        var ids = incoming.Select(a => a.ExternalId).ToList();
        var existing = await db.Artists.Include(a => a.Genres)
            .Where(a => ids.Contains(a.ExternalId))
            .ToDictionaryAsync(a => a.ExternalId, cancellationToken);

        var genres = await GetOrCreateGenresAsync(incoming.SelectMany(a => a.Genres ?? []), cancellationToken);

        foreach (var source in incoming)
        {
            if (!existing.TryGetValue(source.ExternalId, out var artist))
            {
                artist = Artist.Create(source.ExternalId, source.Name, now);
                db.Artists.Add(artist);
                existing[source.ExternalId] = artist;
            }

            artist.UpdateDetails(source.Name, source.ImageUrl);
            if (source.Genres is not null)
            {
                artist.SetGenres(source.Genres.Select(Normalize).Where(n => n.Length > 0).Select(n => genres[n]).Distinct(), now);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return existing.ToDictionary(p => p.Key, p => p.Value.Id);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> UpsertTracksAsync(IEnumerable<ProviderTrack> tracks, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var incoming = tracks.GroupBy(t => t.ExternalId).Select(g => g.First()).ToList();
        if (incoming.Count == 0)
        {
            return new Dictionary<string, Guid>();
        }

        var artistMap = await UpsertArtistsAsync(incoming.SelectMany(t => t.Artists), cancellationToken);
        var albumMap = await UpsertAlbumsAsync(incoming.Select(t => t.Album).OfType<ProviderAlbum>(), cancellationToken);

        var ids = incoming.Select(t => t.ExternalId).ToList();
        var existing = await db.Tracks.Include(t => t.Artists)
            .Where(t => ids.Contains(t.ExternalId))
            .ToDictionaryAsync(t => t.ExternalId, cancellationToken);

        var creditsToSet = new List<(Track Track, List<Guid> ArtistIds)>();
        foreach (var source in incoming)
        {
            var artistIds = source.Artists.Select(a => artistMap[a.ExternalId]).Distinct().ToList();
            var albumId = source.Album is null ? (Guid?)null : albumMap[source.Album.ExternalId];

            if (!existing.TryGetValue(source.ExternalId, out var track))
            {
                track = Track.Create(source.ExternalId, source.Name, now);
                db.Tracks.Add(track);
                existing[source.ExternalId] = track;
                creditsToSet.Add((track, artistIds));
            }
            else if (!track.Artists.OrderBy(a => a.Position).Select(a => a.ArtistId).SequenceEqual(artistIds))
            {
                // Credits changed: delete the old rows first (same keys may be re-added below).
                db.RemoveRange(track.Artists);
                creditsToSet.Add((track, artistIds));
            }

            track.UpdateDetails(source.Name, albumId, source.DurationMs, source.Explicit);
        }

        await db.SaveChangesAsync(cancellationToken);

        if (creditsToSet.Count > 0)
        {
            foreach (var (track, artistIds) in creditsToSet)
            {
                track.SetArtists(artistIds);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return existing.ToDictionary(p => p.Key, p => p.Value.Id);
    }

    public async Task<IReadOnlyList<string>> GetArtistsMissingGenresAsync(Guid userId, int limit, CancellationToken cancellationToken = default)
    {
        // Tracks this user actually has, in any list.
        var userTrackIds = db.UserTopTracks.Where(t => t.UserId == userId).Select(t => t.TrackId)
            .Concat(db.SavedTracks.Where(s => s.UserId == userId).Select(s => s.TrackId))
            .Concat(db.PlayHistory.Where(p => p.UserId == userId).Select(p => p.TrackId));

        // Main credits only, most frequent first: those matter most for the user's genre mix.
        return await db.Set<TrackArtist>()
            .Where(ta => ta.Position == 0 && userTrackIds.Contains(ta.TrackId) && ta.Artist!.GenresUpdatedAt == null)
            .GroupBy(ta => ta.Artist!.ExternalId)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task ReplaceTopArtistsAsync(Guid userId, TopTimeRange range, DateOnly date, IReadOnlyList<Guid> artistIdsByRank, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        // Re-syncing the same day replaces that day's snapshot; earlier days are kept for taste-evolution.
        await db.UserTopArtists.Where(x => x.UserId == userId && x.TimeRange == range && x.SnapshotDate == date)
            .ExecuteDeleteAsync(cancellationToken);
        db.UserTopArtists.AddRange(artistIdsByRank.Select((id, i) => UserTopArtist.Create(userId, id, range, i + 1, date, now)));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceTopTracksAsync(Guid userId, TopTimeRange range, DateOnly date, IReadOnlyList<Guid> trackIdsByRank, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        await db.UserTopTracks.Where(x => x.UserId == userId && x.TimeRange == range && x.SnapshotDate == date)
            .ExecuteDeleteAsync(cancellationToken);
        db.UserTopTracks.AddRange(trackIdsByRank.Select((id, i) => UserTopTrack.Create(userId, id, range, i + 1, date, now)));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceSavedTracksAsync(Guid userId, IReadOnlyList<(Guid TrackId, DateTimeOffset SavedAt)> saved, CancellationToken cancellationToken = default)
    {
        // Liked Songs mirror Spotify: un-liked tracks disappear here too.
        await db.SavedTracks.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        db.SavedTracks.AddRange(saved.Select(s => new SavedTrack(userId, s.TrackId, s.SavedAt)));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplacePlaylistsAsync(Guid userId, IReadOnlyList<(ProviderPlaylist Playlist, IReadOnlyList<Guid> TrackIds)> playlists, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        // PlaylistTracks go with them (cascade delete in the database).
        await db.Playlists.Where(p => p.UserId == userId).ExecuteDeleteAsync(cancellationToken);

        foreach (var (source, trackIds) in playlists.GroupBy(p => p.Playlist.ExternalId).Select(g => g.First()))
        {
            var playlist = Playlist.Create(userId, source.ExternalId, source.Name, source.ImageUrl,
                source.OwnedOrCollaborative, source.TrackCount, now);
            playlist.SetTracks(trackIds);
            db.Playlists.Add(playlist);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> AddPlaysAsync(Guid userId, IReadOnlyList<(Guid TrackId, DateTimeOffset PlayedAt)> plays, CancellationToken cancellationToken = default)
    {
        if (plays.Count == 0)
        {
            return 0;
        }

        var times = plays.Select(p => p.PlayedAt).ToList();
        var known = (await db.PlayHistory
                .Where(p => p.UserId == userId && times.Contains(p.PlayedAt))
                .Select(p => p.PlayedAt)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var fresh = plays
            .Where(p => !known.Contains(p.PlayedAt))
            .DistinctBy(p => p.PlayedAt)
            .Select(p => new PlayEvent(userId, p.TrackId, p.PlayedAt))
            .ToList();

        db.PlayHistory.AddRange(fresh);
        await db.SaveChangesAsync(cancellationToken);
        return fresh.Count;
    }

    private async Task<IReadOnlyDictionary<string, Guid>> UpsertAlbumsAsync(IEnumerable<ProviderAlbum> albums, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var incoming = albums.GroupBy(a => a.ExternalId).Select(g => g.First()).ToList();
        var ids = incoming.Select(a => a.ExternalId).ToList();
        var existing = await db.Albums.Where(a => ids.Contains(a.ExternalId)).ToDictionaryAsync(a => a.ExternalId, cancellationToken);

        foreach (var source in incoming)
        {
            if (!existing.TryGetValue(source.ExternalId, out var album))
            {
                album = Album.Create(source.ExternalId, source.Name, now);
                db.Albums.Add(album);
                existing[source.ExternalId] = album;
            }

            album.UpdateDetails(source.Name, source.ImageUrl, source.ReleaseDate);
        }

        await db.SaveChangesAsync(cancellationToken);
        return existing.ToDictionary(p => p.Key, p => p.Value.Id);
    }

    private async Task<Dictionary<string, Genre>> GetOrCreateGenresAsync(IEnumerable<string> names, CancellationToken cancellationToken)
    {
        var wanted = names.Select(Normalize).Where(n => n.Length > 0).Distinct().ToList();
        var genres = await db.Genres.Where(g => wanted.Contains(g.Name)).ToDictionaryAsync(g => g.Name, cancellationToken);

        foreach (var name in wanted.Where(n => !genres.ContainsKey(n)))
        {
            var genre = Genre.Create(name);
            db.Genres.Add(genre);
            genres[name] = genre;
        }

        return genres;
    }

    private static string Normalize(string genre) => genre.Trim().ToLowerInvariant();
}
