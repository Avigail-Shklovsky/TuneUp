using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TuneUp.Application.Auth;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.IntegrationTests.Infrastructure;

namespace TuneUp.IntegrationTests;

/// <summary>
/// The full OAuth flow through the real API and database, with Spotify itself replaced by a fake
/// (the real accounts.spotify.com needs a person to click "Agree").
/// </summary>
public class SpotifyEndpointTests : IClassFixture<TuneUpApiFactory>
{
    private const string RedirectUri = "http://127.0.0.1:5051/api/integrations/spotify/callback";

    private readonly WebApplicationFactory<Program> _factory;

    public SpotifyEndpointTests(TuneUpApiFactory baseFactory)
    {
        _factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Spotify:RedirectUri", RedirectUri);
            builder.UseSetting("Client:BaseUrl", "http://localhost:4200/");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISpotifyAuthClient>();
                services.AddSingleton<ISpotifyAuthClient, FakeSpotify>();
            });
        });
    }

    /// <summary>A browser-like client: keeps cookies, but lets the test inspect each redirect.</summary>
    private HttpClient CreateBrowser() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    private static async Task<string> SignUpAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = $"user-{Guid.NewGuid():N}@example.com", password = "Sup3rSecret!", displayName = "Bass Player" });
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return auth!.AccessToken;
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>Runs steps 1–2 and returns the state Spotify would send back.</summary>
    private static async Task<string> StartConnectingAsync(HttpClient browser, string token)
    {
        var linkResponse = await browser.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/connect-link", token));
        Assert.Equal(HttpStatusCode.OK, linkResponse.StatusCode);
        var link = await linkResponse.Content.ReadFromJsonAsync<SpotifyLink>();

        // The link points at the redirect URI's host (127.0.0.1:5051); the test server answers any host.
        Assert.StartsWith("http://127.0.0.1:5051/api/integrations/spotify/connect?ticket=", link!.Url);
        var connect = await browser.GetAsync(new Uri(link.Url).PathAndQuery);

        Assert.Equal(HttpStatusCode.Redirect, connect.StatusCode);
        var authorize = connect.Headers.Location!;
        Assert.Equal("accounts.example", authorize.Host);
        return HttpUtility.ParseQueryString(authorize.Query)["state"]!;
    }

    private static async Task<SpotifyStatusDto> GetStatusAsync(HttpClient client, string token)
    {
        var response = await client.SendAsync(Authorized(HttpMethod.Get, "/api/integrations/spotify/status", token));
        return (await response.Content.ReadFromJsonAsync<SpotifyStatusDto>())!;
    }

    [Fact]
    public async Task FullFlow_ConnectsAccount_AndRedirectsBackToApp()
    {
        var browser = CreateBrowser();
        var token = await SignUpAsync(browser);
        var state = await StartConnectingAsync(browser, token);

        var callback = await browser.GetAsync($"/api/integrations/spotify/callback?code=good-code&state={state}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("http://localhost:4200/?spotify=connected", callback.Headers.Location!.ToString());
        var status = await GetStatusAsync(browser, token);
        Assert.True(status.Connected);
        Assert.Equal("Demo Bassist", status.DisplayName);
    }

    [Fact]
    public async Task Connect_SetsHttpOnlyLaxFlowCookie()
    {
        var browser = CreateBrowser();
        var token = await SignUpAsync(browser);
        var link = await (await browser.SendAsync(Authorized(HttpMethod.Post, "/api/integrations/spotify/connect-link", token)))
            .Content.ReadFromJsonAsync<SpotifyLink>();

        var connect = await browser.GetAsync(new Uri(link!.Url).PathAndQuery);

        var cookie = Assert.Single(connect.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith("tuneup_spotify_flow=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("path=/api/integrations/spotify", cookie);
    }

    [Fact]
    public async Task Callback_FromAnotherBrowser_IsRejected()
    {
        // The attacker starts a flow, then tricks the victim's browser (no flow cookie) into the callback.
        var attacker = CreateBrowser();
        var state = await StartConnectingAsync(attacker, await SignUpAsync(attacker));
        var victim = CreateBrowser();
        var victimToken = await SignUpAsync(victim);

        var callback = await victim.GetAsync($"/api/integrations/spotify/callback?code=good-code&state={state}");

        Assert.Equal("http://localhost:4200/?spotify=error&reason=spotify.invalid_flow", callback.Headers.Location!.ToString());
        Assert.False((await GetStatusAsync(victim, victimToken)).Connected);
    }

    [Fact]
    public async Task Callback_WhenUserCancels_RedirectsWithAccessDenied()
    {
        var browser = CreateBrowser();
        var token = await SignUpAsync(browser);
        var state = await StartConnectingAsync(browser, token);

        var callback = await browser.GetAsync($"/api/integrations/spotify/callback?error=access_denied&state={state}");

        Assert.Equal("http://localhost:4200/?spotify=error&reason=spotify.access_denied", callback.Headers.Location!.ToString());
        Assert.False((await GetStatusAsync(browser, token)).Connected);
    }

    [Fact]
    public async Task Connect_WithBadTicket_RedirectsWithError()
    {
        var response = await CreateBrowser().GetAsync("/api/integrations/spotify/connect?ticket=forged");

        Assert.Equal("http://localhost:4200/?spotify=error&reason=spotify.invalid_ticket", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Disconnect_ForgetsAccount()
    {
        var browser = CreateBrowser();
        var token = await SignUpAsync(browser);
        var state = await StartConnectingAsync(browser, token);
        await browser.GetAsync($"/api/integrations/spotify/callback?code=good-code&state={state}");

        var response = await browser.SendAsync(Authorized(HttpMethod.Delete, "/api/integrations/spotify/disconnect", token));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False((await GetStatusAsync(browser, token)).Connected);
    }

    [Theory]
    [InlineData("POST", "/api/integrations/spotify/connect-link")]
    [InlineData("GET", "/api/integrations/spotify/status")]
    [InlineData("DELETE", "/api/integrations/spotify/disconnect")]
    public async Task SignedInEndpoints_WithoutToken_Return401(string method, string url)
    {
        var response = await CreateBrowser().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record SpotifyLink(string Url);

    private sealed class FakeSpotify : ISpotifyAuthClient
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
    }
}
