using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Application.Music;
using TuneUp.Domain.Music;

namespace TuneUp.Infrastructure.Integrations.Spotify;

/// <summary>
/// Reads a user's library from the Spotify Web API and maps it to provider-neutral models.
/// Written against the Feb 2026 Development Mode rules: playlist contents live under /items (field "item"),
/// bulk artist lookups are gone, and only owned/collaborative playlists return their contents.
/// </summary>
public sealed class SpotifyApiClient(
    HttpClient http,
    IOptions<SpotifyOptions> options,
    ILogger<SpotifyApiClient> logger) : ISpotifyApiClient
{
    private const int PageSize = 50;
    private readonly Uri _api = options.Value.ApiBaseUrl;

    public async Task<IReadOnlyList<ProviderArtist>> GetTopArtistsAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default)
    {
        var page = await GetAsync<Paging<ArtistJson>>(accessToken, $"me/top/artists?time_range={RangeParam(range)}&limit={PageSize}", cancellationToken);
        return page.Items.Where(a => a?.Id is not null).Select(a => ToArtist(a!)).ToList();
    }

    public async Task<IReadOnlyList<ProviderTrack>> GetTopTracksAsync(string accessToken, TopTimeRange range, CancellationToken cancellationToken = default)
    {
        var page = await GetAsync<Paging<TrackJson>>(accessToken, $"me/top/tracks?time_range={RangeParam(range)}&limit={PageSize}", cancellationToken);
        return page.Items.Select(ToTrack).OfType<ProviderTrack>().ToList();
    }

    public async Task<IReadOnlyList<ProviderSavedTrack>> GetSavedTracksAsync(string accessToken, int max, CancellationToken cancellationToken = default)
    {
        var saved = await GetPagesAsync<SavedTrackJson>(accessToken, $"me/tracks?limit={PageSize}", max, cancellationToken);
        return saved
            .Select(s => ToTrack(s.Track) is { } track ? new ProviderSavedTrack(track, s.AddedAt) : null)
            .OfType<ProviderSavedTrack>()
            .ToList();
    }

    public async Task<IReadOnlyList<ProviderPlay>> GetRecentlyPlayedAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        // Spotify keeps only the last 50 plays here, which is why every sync stores them: history builds up over time.
        var page = await GetAsync<Paging<PlayJson>>(accessToken, $"me/player/recently-played?limit={PageSize}", cancellationToken);
        return page.Items
            .Select(p => p is not null && ToTrack(p.Track) is { } track ? new ProviderPlay(track, p.PlayedAt) : null)
            .OfType<ProviderPlay>()
            .ToList();
    }

    public async Task<IReadOnlyList<ProviderPlaylist>> GetPlaylistsAsync(string accessToken, string spotifyUserId, int max, CancellationToken cancellationToken = default)
    {
        var playlists = await GetPagesAsync<PlaylistJson>(accessToken, $"me/playlists?limit={PageSize}", max, cancellationToken);
        return playlists
            .Where(p => p.Id is not null)
            .Select(p => new ProviderPlaylist(
                p.Id!,
                p.Name ?? "Untitled playlist",
                PickImage(p.Images),
                p.Collaborative || p.Owner?.Id == spotifyUserId,
                (p.Items ?? p.Tracks)?.Total ?? 0))
            .ToList();
    }

    public async Task<IReadOnlyList<ProviderTrack>> GetPlaylistTracksAsync(string accessToken, string playlistId, int max, CancellationToken cancellationToken = default)
    {
        var entries = await GetPagesAsync<PlaylistEntryJson>(accessToken, $"playlists/{Uri.EscapeDataString(playlistId)}/items?limit={PageSize}", max, cancellationToken);
        // Entries can be podcast episodes or local files; only real catalog tracks are kept.
        return entries.Select(e => ToTrack(e.Item ?? e.Track)).OfType<ProviderTrack>().ToList();
    }

    public async Task<ProviderArtist?> GetArtistAsync(string accessToken, string artistId, CancellationToken cancellationToken = default)
    {
        var artist = await GetAsync<ArtistJson>(accessToken, $"artists/{Uri.EscapeDataString(artistId)}", cancellationToken);
        return artist.Id is null ? null : ToArtist(artist);
    }

    // ---- HTTP ----

    private async Task<T> GetAsync<T>(string accessToken, string relativeOrAbsolute, CancellationToken cancellationToken)
    {
        var uri = Uri.TryCreate(relativeOrAbsolute, UriKind.Absolute, out var absolute) ? absolute : new Uri(_api, relativeOrAbsolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning("Spotify GET {Path} failed: {Status} {Body}", uri.AbsolutePath, (int)response.StatusCode, body);
            throw new SpotifyApiException((int)response.StatusCode, $"Spotify returned {(int)response.StatusCode} for {uri.AbsolutePath}.");
        }

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new SpotifyApiException(500, $"Spotify returned an empty body for {uri.AbsolutePath}.");
    }

    /// <summary>Follows "next" links until there are no more pages or <paramref name="max"/> items were read.</summary>
    private async Task<List<T>> GetPagesAsync<T>(string accessToken, string firstPage, int max, CancellationToken cancellationToken)
        where T : class
    {
        var all = new List<T>();
        string? next = firstPage;
        while (next is not null && all.Count < max)
        {
            var page = await GetAsync<Paging<T>>(accessToken, next, cancellationToken);
            all.AddRange(page.Items.OfType<T>());
            next = page.Next;
        }

        return all.Take(max).ToList();
    }

    // ---- Mapping ----

    private static string RangeParam(TopTimeRange range) => range switch
    {
        TopTimeRange.ShortTerm => "short_term",
        TopTimeRange.MediumTerm => "medium_term",
        _ => "long_term",
    };

    private static ProviderArtist ToArtist(ArtistJson a) =>
        new(a.Id!, a.Name ?? "Unknown artist", PickImage(a.Images), a.Genres);

    private static ProviderTrack? ToTrack(TrackJson? t)
    {
        if (t is null || t.Id is null || t.IsLocal || (t.Type is not null && t.Type != "track"))
        {
            return null;
        }

        var album = t.Album?.Id is null
            ? null
            : new ProviderAlbum(t.Album.Id, t.Album.Name ?? "Unknown album", PickImage(t.Album.Images), t.Album.ReleaseDate);

        // Artists inside a track are "simplified": no genres or images.
        var artists = (t.Artists ?? [])
            .Where(a => a.Id is not null)
            .Select(a => new ProviderArtist(a.Id!, a.Name ?? "Unknown artist", null, null))
            .ToList();

        return new ProviderTrack(t.Id, t.Name ?? "Untitled", t.DurationMs, t.Explicit, album, artists);
    }

    /// <summary>Spotify lists images largest first; pick one around 300px, which suits cover thumbnails.</summary>
    private static string? PickImage(List<ImageJson>? images) =>
        images is null or { Count: 0 }
            ? null
            : images.OrderBy(i => Math.Abs((i.Width ?? 640) - 300)).First().Url;

    // ---- JSON shapes (only the fields we use) ----

    private sealed record Paging<T>(
        [property: JsonPropertyName("items")] List<T?> Items,
        [property: JsonPropertyName("next")] string? Next);

    private sealed record ImageJson(
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("width")] int? Width);

    private sealed record ArtistJson(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("images")] List<ImageJson>? Images,
        [property: JsonPropertyName("genres")] List<string>? Genres);

    private sealed record AlbumJson(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("images")] List<ImageJson>? Images,
        [property: JsonPropertyName("release_date")] string? ReleaseDate);

    private sealed record TrackJson(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("is_local")] bool IsLocal,
        [property: JsonPropertyName("duration_ms")] int DurationMs,
        [property: JsonPropertyName("explicit")] bool Explicit,
        [property: JsonPropertyName("album")] AlbumJson? Album,
        [property: JsonPropertyName("artists")] List<ArtistJson>? Artists);

    private sealed record SavedTrackJson(
        [property: JsonPropertyName("added_at")] DateTimeOffset AddedAt,
        [property: JsonPropertyName("track")] TrackJson? Track);

    private sealed record PlayJson(
        [property: JsonPropertyName("played_at")] DateTimeOffset PlayedAt,
        [property: JsonPropertyName("track")] TrackJson? Track);

    private sealed record CountJson([property: JsonPropertyName("total")] int Total);

    private sealed record OwnerJson([property: JsonPropertyName("id")] string? Id);

    private sealed record PlaylistJson(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("images")] List<ImageJson>? Images,
        [property: JsonPropertyName("owner")] OwnerJson? Owner,
        [property: JsonPropertyName("collaborative")] bool Collaborative,
        // Renamed from "tracks" to "items" in Feb 2026; read both.
        [property: JsonPropertyName("items")] CountJson? Items,
        [property: JsonPropertyName("tracks")] CountJson? Tracks);

    private sealed record PlaylistEntryJson(
        // Renamed from "track" to "item" in Feb 2026; read both.
        [property: JsonPropertyName("item")] TrackJson? Item,
        [property: JsonPropertyName("track")] TrackJson? Track);
}
