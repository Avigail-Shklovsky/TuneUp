using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using TuneUp.Application.Auth;
using TuneUp.IntegrationTests.Infrastructure;

namespace TuneUp.IntegrationTests;

public class AuthEndpointTests(TuneUpApiFactory factory) : IClassFixture<TuneUpApiFactory>
{
    private const string Password = "Sup3rSecret!";
    private readonly HttpClient _client = factory.CreateClient();

    // Tests share one database, so each test uses its own email.
    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private Task<HttpResponseMessage> RegisterAsync(string email, string password = Password, string displayName = "Bass Player") =>
        _client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName });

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
        Assert.False(string.IsNullOrEmpty(loggedIn!.AccessToken));

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loggedIn.AccessToken);
        var meResponse = await _client.SendAsync(meRequest);

        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<UserDto>();
        Assert.Equal(registered!.User.Id, me!.Id);
        Assert.Equal(email, me.Email);
        Assert.Equal("User", me.Role);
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

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tampered);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
