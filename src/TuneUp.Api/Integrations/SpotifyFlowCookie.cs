namespace TuneUp.Api.Integrations;

/// <summary>
/// Holds the sealed OAuth flow state (user id + state + PKCE verifier) between /connect and /callback.
/// - HttpOnly: page scripts can't read it.
/// - SameSite=Lax: sent on the top-level redirect back from accounts.spotify.com (Strict would drop it).
/// - Path: only sent to the Spotify integration endpoints. Expires with the flow (10 min) and is deleted on callback.
/// </summary>
public static class SpotifyFlowCookie
{
    public const string Name = "tuneup_spotify_flow";
    private const string Path = "/api/integrations/spotify";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, string value, TimeSpan lifetime) =>
        response.Cookies.Append(Name, value, Options(response.HttpContext.Request, lifetime));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response.HttpContext.Request, lifetime: null));

    private static CookieOptions Options(HttpRequest request, TimeSpan? lifetime) => new()
    {
        HttpOnly = true,
        // Spotify only allows plain HTTP on the loopback IP (development); anywhere else the callback is HTTPS.
        Secure = request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = Path,
        MaxAge = lifetime,
        IsEssential = true,
    };
}
