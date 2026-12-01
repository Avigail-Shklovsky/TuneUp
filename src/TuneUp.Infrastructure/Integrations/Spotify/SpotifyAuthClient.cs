using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuneUp.Application.Integrations.Spotify;

namespace TuneUp.Infrastructure.Integrations.Spotify;

/// <summary>Talks to Spotify's Accounts service (OAuth) and the /me endpoint.</summary>
public sealed class SpotifyAuthClient(
    HttpClient http,
    IOptions<SpotifyOptions> options,
    ILogger<SpotifyAuthClient> logger) : ISpotifyAuthClient
{
    private readonly SpotifyOptions _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public string BuildAuthorizeUrl(string state, string codeChallenge)
    {
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = _options.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = _options.RedirectUri,
            ["scope"] = _options.Scopes,
            ["state"] = state,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = codeChallenge,
        };
        var queryString = string.Join('&', query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value ?? string.Empty)}"));
        return $"{new Uri(_options.AccountsBaseUrl, "authorize")}?{queryString}";
    }

    public Task<SpotifyTokens?> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken = default) =>
        RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri!,
            ["code_verifier"] = codeVerifier,
        }, cancellationToken);

    private async Task<SpotifyTokens?> RequestTokensAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.AccountsBaseUrl, "api/token"))
        {
            Content = new FormUrlEncodedContent(form),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}")));

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // The body has an error code ("invalid_grant"...) but never tokens, so it's safe to log.
            logger.LogWarning("Spotify token request ({GrantType}) failed: {Status} {Body}",
                form["grant_type"], (int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
            return null;
        }

        var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        return body is null
            ? null
            : new SpotifyTokens(body.AccessToken, body.RefreshToken, TimeSpan.FromSeconds(body.ExpiresIn), body.Scope ?? string.Empty);
    }

    public Task<SpotifyTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        }, cancellationToken);

    public async Task<SpotifyProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_options.ApiBaseUrl, "me"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // 403 here usually means the Spotify user isn't on the app's allowlist (Development Mode, User Management).
            logger.LogWarning("Spotify /me failed: {Status}", (int)response.StatusCode);
            return null;
        }

        var me = await response.Content.ReadFromJsonAsync<MeResponse>(cancellationToken);
        return me is null ? null : new SpotifyProfile(me.Id, me.DisplayName);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("scope")] string? Scope);

    private sealed record MeResponse(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("display_name")] string? DisplayName);
}
