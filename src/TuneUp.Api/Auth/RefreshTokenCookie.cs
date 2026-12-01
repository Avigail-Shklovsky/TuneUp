namespace TuneUp.Api.Auth;

/// <summary>
/// The refresh token lives in a cookie that:
/// - HttpOnly: JavaScript can't read it, so an XSS bug can't steal it.
/// - Secure: only sent over HTTPS (browsers treat http://localhost as secure for development).
/// - SameSite=Strict: never sent on requests started by other sites, which blocks CSRF.
/// - Path=/api/auth: only sent to the auth endpoints, not with every API call.
/// </summary>
public static class RefreshTokenCookie
{
    public const string Name = "tuneup_refresh";
    private const string Path = "/api/auth";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, string refreshToken, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name, refreshToken, CreateOptions(expiresAt));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, CreateOptions(expires: null));

    private static CookieOptions CreateOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}
