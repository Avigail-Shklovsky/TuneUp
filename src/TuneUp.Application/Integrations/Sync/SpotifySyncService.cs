using Microsoft.Extensions.Logging;
using TuneUp.Application.Common;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Application.Music;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Music;

namespace TuneUp.Application.Integrations.Sync;

public interface ISpotifySyncService
{
    /// <summary>Queues a sync for the user. Fails if Spotify isn't connected or a sync is already in progress.</summary>
    Task<Result<SyncRunDto>> RequestSyncAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Does the actual work. Called by the background worker.</summary>
    Task RunAsync(Guid syncRunId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Imports a user's Spotify data: top artists and tracks (3 time ranges), liked songs, playlists and recent plays.
/// Top lists are stored as dated snapshots; recent plays accumulate across syncs (Spotify only keeps the last 50).
/// </summary>
public sealed class SpotifySyncService(
    IExternalAccountRepository accounts,
    ISyncRunRepository runs,
    ISyncQueue queue,
    SpotifyAccessTokens tokens,
    ISpotifyApiClient spotify,
    IMusicLibraryWriter library,
    TimeProvider timeProvider,
    ILogger<SpotifySyncService> logger) : ISpotifySyncService
{
    // Limits per sync, to stay well inside Spotify's Development Mode quota.
    public const int MaxSavedTracks = 500;
    public const int MaxPlaylists = 50;
    public const int MaxTracksPerPlaylist = 200;
    public const int MaxGenreLookups = 40;

    public static readonly Error NotConnected = new(ErrorType.NotFound, "spotify.not_connected", "Connect Spotify first.");
    public static readonly Error AlreadyRunning = new(ErrorType.Conflict, "sync.already_running", "A sync is already in progress.");

    public async Task<Result<SyncRunDto>> RequestSyncAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (await accounts.GetAsync(userId, MusicProvider.Spotify, cancellationToken) is null)
        {
            return NotConnected;
        }

        var now = timeProvider.GetUtcNow();
        var latest = await runs.GetLatestAsync(userId, MusicProvider.Spotify, cancellationToken);
        if (latest is not null && latest.IsActive(now))
        {
            return AlreadyRunning;
        }

        var run = SyncRun.Queue(userId, MusicProvider.Spotify, now);
        runs.Add(run);
        await runs.SaveChangesAsync(cancellationToken);
        await queue.EnqueueAsync(run.Id, cancellationToken);

        return SyncRunDto.From(run);
    }

    public async Task RunAsync(Guid syncRunId, CancellationToken cancellationToken = default)
    {
        var run = await runs.GetAsync(syncRunId, cancellationToken);
        if (run is null || run.Status != SyncStatus.Queued)
        {
            return;
        }

        run.Start(timeProvider.GetUtcNow());
        await runs.SaveChangesAsync(cancellationToken);

        try
        {
            await ImportAsync(run, cancellationToken);
        }
        catch (SpotifyApiException ex) when (ex.IsAuthorizationProblem)
        {
            logger.LogWarning(ex, "Sync {RunId}: Spotify refused access", run.Id);
            run.Fail("Spotify refused access. Reconnect Spotify, and make sure your account is on the app's user list.", timeProvider.GetUtcNow());
        }
        catch (SpotifyApiException ex)
        {
            logger.LogWarning(ex, "Sync {RunId}: Spotify API error", run.Id);
            run.Fail(ex.StatusCode == 429
                ? "Spotify asked us to slow down. Try again in a little while."
                : "Spotify is having trouble right now. Try again later.", timeProvider.GetUtcNow());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Fail("The sync was interrupted. Try again.", timeProvider.GetUtcNow());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Sync {RunId} failed", run.Id);
            run.Fail("Something went wrong during the sync. Try again.", timeProvider.GetUtcNow());
        }

        // Record the outcome even if the sync itself was cancelled.
        await runs.SaveChangesAsync(CancellationToken.None);
    }

    private async Task ImportAsync(SyncRun run, CancellationToken ct)
    {
        var account = await accounts.GetAsync(run.UserId, MusicProvider.Spotify, ct);
        if (account is null)
        {
            run.Fail("Spotify isn't connected anymore.", timeProvider.GetUtcNow());
            return;
        }

        var token = await tokens.GetAsync(account, ct);
        if (!token.IsSuccess)
        {
            run.Fail(token.Error!.Message, timeProvider.GetUtcNow());
            return;
        }

        var accessToken = token.Value;
        var fetched = await FetchAsync(accessToken, account.ExternalUserId, run.Id, ct);

        // ---- Catalog ----
        var topArtistMap = await library.UpsertArtistsAsync(fetched.TopArtists.Values.SelectMany(a => a), ct);
        var trackMap = await library.UpsertTracksAsync(fetched.AllTracks, ct);

        // ---- User data ----
        var now = timeProvider.GetUtcNow();
        var snapshotDate = DateOnly.FromDateTime(now.UtcDateTime);

        foreach (var (range, artists) in fetched.TopArtists)
        {
            await library.ReplaceTopArtistsAsync(run.UserId, range, snapshotDate,
                artists.Select(a => topArtistMap[a.ExternalId]).Distinct().ToList(), ct);
        }

        foreach (var (range, tracks) in fetched.TopTracks)
        {
            await library.ReplaceTopTracksAsync(run.UserId, range, snapshotDate,
                tracks.Select(t => trackMap[t.ExternalId]).Distinct().ToList(), ct);
        }

        await library.ReplaceSavedTracksAsync(run.UserId,
            fetched.SavedTracks
                .GroupBy(s => s.Track.ExternalId)
                .Select(g => (trackMap[g.Key], g.First().SavedAt))
                .ToList(), ct);

        await library.ReplacePlaylistsAsync(run.UserId,
            fetched.Playlists
                .Select(p => (p.Playlist, (IReadOnlyList<Guid>)p.Tracks.Select(t => trackMap[t.ExternalId]).ToList()))
                .ToList(), ct);

        var newPlays = await library.AddPlaysAsync(run.UserId,
            fetched.RecentPlays.Select(p => (trackMap[p.Track.ExternalId], p.PlayedAt)).ToList(), ct);

        // ---- Genres for artists we only know from track credits ----
        // Since Feb 2026 Spotify omits "genres" entirely for Development Mode apps. If the top artists came back
        // without them, per-artist lookups would only burn quota, so skip them (genres will need another source).
        var spotifyProvidesGenres = fetched.TopArtists.Values.SelectMany(a => a).Any(a => a.Genres is not null);
        if (spotifyProvidesGenres)
        {
            await BackfillGenresAsync(run.UserId, accessToken, ct);
        }
        else
        {
            logger.LogInformation("Sync {RunId}: Spotify returned no genre data for this app; skipped genre lookups", run.Id);
        }

        account.MarkSynced(timeProvider.GetUtcNow());

        var artistCount = topArtistMap.Count + fetched.AllTracks.SelectMany(t => t.Artists).Select(a => a.ExternalId)
            .Except(topArtistMap.Keys).Distinct().Count();
        run.Succeed(artistCount, trackMap.Count, fetched.Playlists.Count, newPlays, timeProvider.GetUtcNow());

        logger.LogInformation("Sync {RunId} done: {Artists} artists, {Tracks} tracks, {Playlists} playlists, {Plays} new plays",
            run.Id, artistCount, trackMap.Count, fetched.Playlists.Count, newPlays);
    }

    private async Task<ProviderLibrary> FetchAsync(string accessToken, string spotifyUserId, Guid runId, CancellationToken ct)
    {
        var fetched = new ProviderLibrary();

        foreach (var range in Enum.GetValues<TopTimeRange>())
        {
            fetched.TopArtists[range] = await spotify.GetTopArtistsAsync(accessToken, range, ct);
            fetched.TopTracks[range] = await spotify.GetTopTracksAsync(accessToken, range, ct);
        }

        fetched.SavedTracks.AddRange(await spotify.GetSavedTracksAsync(accessToken, MaxSavedTracks, ct));
        fetched.RecentPlays.AddRange(await spotify.GetRecentlyPlayedAsync(accessToken, ct));

        foreach (var playlist in await spotify.GetPlaylistsAsync(accessToken, spotifyUserId, MaxPlaylists, ct))
        {
            IReadOnlyList<ProviderTrack> tracks = [];
            if (playlist.OwnedOrCollaborative && playlist.TrackCount > 0)
            {
                try
                {
                    tracks = await spotify.GetPlaylistTracksAsync(accessToken, playlist.ExternalId, MaxTracksPerPlaylist, ct);
                }
                catch (SpotifyApiException ex) when (!ex.IsAuthorizationProblem || ex.StatusCode == 403)
                {
                    // One unreadable playlist shouldn't sink the whole sync.
                    logger.LogInformation("Sync {RunId}: skipped contents of playlist {PlaylistId} ({Status})", runId, playlist.ExternalId, ex.StatusCode);
                }
            }

            fetched.Playlists.Add(new PlaylistWithTracks(playlist, tracks));
        }

        return fetched;
    }

    private async Task BackfillGenresAsync(Guid userId, string accessToken, CancellationToken ct)
    {
        var missing = await library.GetArtistsMissingGenresAsync(userId, MaxGenreLookups, ct);
        var detailed = new List<ProviderArtist>();
        foreach (var artistId in missing)
        {
            try
            {
                var artist = await spotify.GetArtistAsync(accessToken, artistId, ct);
                if (artist is null)
                {
                    continue;
                }

                if (artist.Genres is null)
                {
                    // No genre field at all: Spotify isn't giving genres out. Don't record "no genres", just stop.
                    break;
                }

                detailed.Add(artist);
            }
            catch (SpotifyApiException ex) when (ex.StatusCode is 404 or 429)
            {
                // Missing artist, or we've used up the quota for now: stop here, the next sync continues.
                if (ex.StatusCode == 429)
                {
                    break;
                }
            }
        }

        if (detailed.Count > 0)
        {
            await library.UpsertArtistsAsync(detailed, ct);
        }
    }
}
