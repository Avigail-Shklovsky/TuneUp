using TuneUp.Application.Integrations.Spotify;
using TuneUp.Domain.Integrations;

namespace TuneUp.UnitTests.Integrations;

internal sealed class FakeSpotifyAuthClient : ISpotifyAuthClient
{
    public bool IsConfigured { get; set; } = true;

    public string? LastState { get; private set; }
    public string? LastCodeChallenge { get; private set; }
    public string? LastCodeVerifier { get; private set; }

    /// <summary>Codes Spotify "accepts". Anything else fails like an expired or reused code.</summary>
    public string ValidCode { get; set; } = "good-code";

    public SpotifyProfile? Profile { get; set; } = new("spotify-user-1", "Demo Bassist");

    public string BuildAuthorizeUrl(string state, string codeChallenge)
    {
        LastState = state;
        LastCodeChallenge = codeChallenge;
        return $"https://accounts.example/authorize?state={state}&code_challenge={codeChallenge}";
    }

    public Task<SpotifyTokens?> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken = default)
    {
        LastCodeVerifier = codeVerifier;
        return Task.FromResult(code == ValidCode
            ? new SpotifyTokens("access-123", "refresh-456", TimeSpan.FromHours(1), "user-top-read")
            : null);
    }

    public Task<SpotifyProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken = default) =>
        Task.FromResult(Profile);
}

internal sealed class InMemoryExternalAccountRepository : IExternalAccountRepository
{
    public List<ExternalAccount> Accounts { get; } = [];
    public int Saves { get; private set; }

    public Task<ExternalAccount?> GetAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.UserId == userId && a.Provider == provider));

    public void Add(ExternalAccount account) => Accounts.Add(account);

    public void Remove(ExternalAccount account) => Accounts.Remove(account);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.CompletedTask;
    }
}
