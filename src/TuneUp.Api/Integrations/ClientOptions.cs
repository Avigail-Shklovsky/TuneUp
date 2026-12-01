namespace TuneUp.Api.Integrations;

/// <summary>Where the Angular app lives, so server-side redirects (e.g. after the Spotify callback) can send users back.</summary>
public sealed class ClientOptions
{
    public const string SectionName = "Client";

    public Uri BaseUrl { get; init; } = new("http://localhost:4200/");
}
