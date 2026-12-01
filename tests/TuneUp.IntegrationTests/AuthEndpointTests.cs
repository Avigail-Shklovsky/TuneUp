using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TuneUp.Application.Auth;
using TuneUp.IntegrationTests.Infrastructure;

namespace TuneUp.IntegrationTests;

public class AuthEndpointTests(TuneUpApiFactory factory) : IClassFixture<TuneUpApiFactory>
{
    private const string Password = "Sup3rSecret!";
    private const string RefreshCookie = "tuneup_refresh";

    // HTTPS so the Secure refresh cookie is stored and sent back, like a real browser would.
    // xUnit creates a new instance per test, so every test gets its own cookie jar.
    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
    });

    // Tests share one database, so each test uses its own email.
    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private Task<HttpResponseMessage> RegisterAsync(string email, string password = Password, string displayName = "Bass Player") =>
        _client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName });

    private async Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request);
    }

    /// <summary>Sends a refresh request with an explicit cookie value, bypassing the client's cookie jar.</summary>
    private async Task<HttpResponseMessage> RefreshWithCookieAsync(string refreshToken)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{RefreshCookie}={refreshToken}");
        return await client.SendAsync(request);
    }

    private static string GetSetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith($"{RefreshCookie}="));

    private static string GetRefreshTokenValue(HttpResponseMessage response) =>
        GetSetCookie(response).Split(';')[0][(RefreshCookie.Length + 1)..];

    // ---- Register / login / me ----

    [Fact]
    public async Task Register_ThenLogin_ThenMe_ReturnsSameUser()
    {
        var email = UniqueEmail();

        var registerResponse = await RegisterAsync(email);
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var registered = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loggedIn = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();

        var meResponse = await GetMeAsync(loggedIn!.AccessToken);

        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<UserDto>();
        Assert.Equal(registered!.User.Id, me!.Id);
        Assert.Equal(email, me.Email);
        Assert.Equal("User", me.Role);
    }

    [Fact]
    public async Task Login_SetsSecureHttpOnlyRefreshCookie_AndKeepsTokenOutOfBody()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);

        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        var cookie = GetSetCookie(response).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("path=/api/auth", cookie);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(GetRefreshTokenValue(response), body);
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_Returns409()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);

        var response = await RegisterAsync(email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", Password, "Bass Player")]
    [InlineData("valid@example.com", "short", "Bass Player")]
    [InlineData("valid@example.com", Password, "")]
    public async Task Register_WithInvalidInput_Returns400(string email, string password, string displayName)
    {
        var response = await RegisterAsync(email, password, displayName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var email = UniqueEmail();
        await RegisterAsync(email);

        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTamperedToken_Returns401()
    {
        var registered = await (await RegisterAsync(UniqueEmail())).Content.ReadFromJsonAsync<AuthResponse>();
        var tampered = registered!.AccessToken[..^4] + "AAAA";

        var response = await GetMeAsync(tampered);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---- Refresh / logout ----

    [Fact]
    public async Task Refresh_WithCookie_ReturnsWorkingAccessToken()
    {
        await RegisterAsync(UniqueEmail());

        var response = await _client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(refreshed!.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutCookie_Returns401()
    {
        var response = await _client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_ReplayingOldToken_Returns401AndEndsSession()
    {
        var registerResponse = await RegisterAsync(UniqueEmail());
        var original = GetRefreshTokenValue(registerResponse);
        var rotated = GetRefreshTokenValue(await RefreshWithCookieAsync(original));

        var replay = await RefreshWithCookieAsync(original);

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshWithCookieAsync(rotated)).StatusCode);
    }

    [Fact]
    public async Task Logout_ThenRefresh_Returns401()
    {
        var registerResponse = await RegisterAsync(UniqueEmail());
        var refreshToken = GetRefreshTokenValue(registerResponse);

        var logout = await _client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("expires=thu, 01 jan 1970", GetSetCookie(logout).ToLowerInvariant());
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshWithCookieAsync(refreshToken)).StatusCode);
    }
}
