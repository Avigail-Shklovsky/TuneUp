using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TuneUp.Application.Auth;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Domain.Music;
using TuneUp.Infrastructure.Persistence;
using TuneUp.IntegrationTests.Infrastructure;

namespace TuneUp.IntegrationTests;

/// <summary>
/// Importing a Spotify library end to end: real API, background worker and SQL Server; Spotify replaced by
/// <see cref="FakeSpotifyApi"/>.
/// </summary>
public class SpotifySyncTests : IClassFixture<TuneUpApiFactory>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly FakeSpotifyApi _spotifyApi = new();

    public SpotifySyncTests(TuneUpApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Spotify:RedirectUri", "http://127.0.0.1:5051/api/integrations/spotify/callback");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISpotifyAuthClient>();
                services.AddSingleton<ISpotifyAuthClient, FakeSpotifyAuth>();
                services.RemoveAll<ISpotifyApiClient>();
                services.AddSingleton<ISpotifyApiClient>(_spotifyApi);
            });
        });
    }

    private sealed record Session(HttpClient Client, string Token, Guid UserId);

    private async Task<Session> SignUpAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = $"user-{Guid.NewGuid():N}@example.com", password = "Sup3rSecret!", displayName = "Bass Player" });
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        return new Session(client, auth.AccessToken, auth.User.Id);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string url, Session session)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        return request;
    }

    /// <summary>Runs the OAuth flow against the fakes. The callback queues the first sync.</summary>
    private static async Task ConnectAsync(Session session)
    {
        var link = await (await session.Client.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/connect-link", session)))
            .Content.ReadFromJsonAsync<LinkDto>();
        var connect = await session.Client.GetAsync(new Uri(link!.Url).PathAndQuery);
        var state = HttpUtility.ParseQueryString(connect.Headers.Location!.Query)["state"];
        await session.Client.GetAsync($"/api/integrations/spotify/callback?code=good-code&state={state}");
    }

    private static async Task<SpotifyStatusDto> WaitForSyncAsync(Session session, Guid? afterRunId = null)
    {
        for (var i = 0; i < 100; i++)
        {
            var status = (await (await session.Client.SendAsync(Authorized(HttpMethod.Get, "/api/integrations/spotify/status", session)))
                .Content.ReadFromJsonAsync<SpotifyStatusDto>())!;
            if (status.LastSync is { Status: "Succeeded" or "Failed" } done && done.Id != afterRunId)
            {
                return status;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Sync did not finish in time.");
    }

    private async Task<T> QueryAsync<T>(Func<TuneUpDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TuneUpDbContext>());
    }

    [Fact]
    public async Task Connecting_RunsFirstSync_AndStoresTheLibrary()
    {
        var session = await SignUpAsync();

        await ConnectAsync(session);
        var status = await WaitForSyncAsync(session);

        Assert.Equal("Succeeded", status.LastSync!.Status);
        Assert.NotNull(status.LastSyncAt);
        Assert.Equal(3, status.LastSync.ArtistCount);
        Assert.Equal(3, status.LastSync.TrackCount);
        Assert.Equal(2, status.LastSync.PlaylistCount);
        Assert.Equal(2, status.LastSync.NewPlayCount);

        var userId = session.UserId;

        // Top artists: one dated snapshot per time range, in Spotify's order.
        var shortTerm = await QueryAsync(db => db.UserTopArtists
            .Where(t => t.UserId == userId && t.TimeRange == TopTimeRange.ShortTerm)
            .OrderBy(t => t.Rank).Select(t => t.Artist!.Name).ToListAsync());
        Assert.Equal(["Red Hot Chili Peppers", "Muse"], shortTerm);
        Assert.Equal(6, await QueryAsync(db => db.UserTopArtists.CountAsync(t => t.UserId == userId)));

        // Genres: from top artists directly, and looked up for artists only known from track credits (Queen).
        var genresByArtist = await QueryAsync(db => db.Artists.Include(a => a.Genres)
            .Where(a => a.ExternalId == "ar-muse" || a.ExternalId == "ar-queen")
            .ToDictionaryAsync(a => a.Name, a => a.Genres.Select(g => g.Name).OrderBy(n => n).ToList()));
        Assert.Equal(["alternative rock", "space rock"], genresByArtist["Muse"]);
        Assert.Equal(["classic rock", "glam rock"], genresByArtist["Queen"]);

        // Tracks with album and credits.
        var hysteria = await QueryAsync(db => db.Tracks.Include(t => t.Album).Include(t => t.Artists).ThenInclude(a => a.Artist)
            .SingleAsync(t => t.ExternalId == "tr-hysteria"));
        Assert.Equal("Absolution", hysteria.Album!.Name);
        Assert.Equal("Muse", Assert.Single(hysteria.Artists).Artist!.Name);
        Assert.Null(hysteria.Tempo); // Audio features aren't available from Spotify anymore.

        // Liked songs, plays, and playlist contents only for the user's own playlist.
        Assert.Equal(1, await QueryAsync(db => db.SavedTracks.CountAsync(s => s.UserId == userId)));
        Assert.Equal(2, await QueryAsync(db => db.PlayHistory.CountAsync(p => p.UserId == userId)));
        var playlists = await QueryAsync(db => db.Playlists.Where(p => p.UserId == userId)
            .Select(p => new { p.Name, Count = p.Tracks.Count })
            .ToDictionaryAsync(p => p.Name, p => p.Count));
        Assert.Equal(2, playlists["Bass practice"]);
        Assert.Equal(0, playlists["Someone else's mix"]);
    }

    [Fact]
    public async Task SyncingAgain_DoesNotDuplicate_AndAccumulatesNewPlays()
    {
        var session = await SignUpAsync();
        await ConnectAsync(session);
        var first = await WaitForSyncAsync(session);
        var tracksBefore = await QueryAsync(db => db.Tracks.CountAsync());
        var lookupsBefore = _spotifyApi.ArtistLookups;

        _spotifyApi.Plays.Add(new(FakeSpotifyApi.OneBites, new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero)));
        var request = await session.Client.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/sync", session));
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        var second = await WaitForSyncAsync(session, afterRunId: first.LastSync!.Id);

        Assert.Equal("Succeeded", second.LastSync!.Status);
        Assert.Equal(1, second.LastSync.NewPlayCount);
        Assert.Equal(tracksBefore, await QueryAsync(db => db.Tracks.CountAsync()));
        Assert.Equal(1, await QueryAsync(db => db.Artists.CountAsync(a => a.ExternalId == "ar-muse")));
        // Same day: the snapshot is replaced, not added to.
        Assert.Equal(6, await QueryAsync(db => db.UserTopArtists.CountAsync(t => t.UserId == session.UserId)));
        Assert.Equal(3, await QueryAsync(db => db.PlayHistory.CountAsync(p => p.UserId == session.UserId)));
        // Genres already known aren't looked up again.
        Assert.Equal(lookupsBefore, _spotifyApi.ArtistLookups);
    }

    [Fact]
    public async Task SecondSyncWhileOneIsRunning_Returns409()
    {
        var session = await SignUpAsync();
        _spotifyApi.Gate = new TaskCompletionSource();
        try
        {
            await ConnectAsync(session); // First sync starts and waits at the gate.

            var response = await session.Client.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/sync", session));

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
        finally
        {
            _spotifyApi.Gate.SetResult();
            _spotifyApi.Gate = null;
        }

        Assert.Equal("Succeeded", (await WaitForSyncAsync(session)).LastSync!.Status);
    }

    [Fact]
    public async Task WhenSpotifyWithholdsGenres_SkipsGenreLookups()
    {
        _spotifyApi.WithholdGenres = true;
        var session = await SignUpAsync();

        await ConnectAsync(session);
        var status = await WaitForSyncAsync(session);

        Assert.Equal("Succeeded", status.LastSync!.Status);
        // No per-artist requests that can't return anything useful (and so no artist gets marked "checked").
        Assert.Equal(0, _spotifyApi.ArtistLookups);
    }

    [Fact]
    public async Task Sync_WithoutSpotify_Returns404()
    {
        var session = await SignUpAsync();

        var response = await session.Client.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/sync", session));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed record LinkDto(string Url);
}
