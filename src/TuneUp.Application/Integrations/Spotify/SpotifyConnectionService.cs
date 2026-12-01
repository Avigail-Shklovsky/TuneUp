using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TuneUp.Application.Common;
using TuneUp.Application.Integrations.Sync;
using TuneUp.Domain.Integrations;

namespace TuneUp.Application.Integrations.Spotify;

public interface ISpotifyConnectionService
{
    Result<string> CreateConnectTicket(Guid userId);
    Result<SpotifyAuthorizationStart> BeginAuthorization(string? ticket);
    /// <summary>Stores the connection. Returns the TuneUp user id it was stored for.</summary>
    Task<Result<Guid>> CompleteAuthorizationAsync(string? flowState, string? state, string? code, string? error, CancellationToken cancellationToken = default);
    Task<SpotifyStatusDto> GetStatusAsync(Guid userId, CancellationToken cancellationToken = default);
    Task DisconnectAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Connects a TuneUp user to their Spotify account with OAuth 2.0 (authorization code + PKCE).
///
/// The flow spans three requests and two hosts, so each hand-off is sealed (encrypted + signed):
/// 1. The signed-in app asks for a short-lived <b>connect ticket</b> (proves which TuneUp user is connecting).
/// 2. The browser opens /connect?ticket=…: we create a random <b>state</b> and PKCE <b>verifier</b>, seal them with
///    the user id into a cookie, and redirect to Spotify.
/// 3. Spotify redirects back to /callback with a code and the state. The state must match the cookie's,
///    which proves the callback belongs to the flow this same browser started (blocks CSRF / account mix-ups).
/// </summary>
public sealed class SpotifyConnectionService(
    ISpotifyAuthClient spotify,
    IExternalAccountRepository accounts,
    ISyncRunRepository syncRuns,
    IDataSealer sealer,
    TimeProvider timeProvider) : ISpotifyConnectionService
{
    public const string TicketPurpose = "spotify.connect-ticket";
    public const string FlowPurpose = "spotify.oauth-flow";
    public const string TokenPurpose = "spotify.tokens";

    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);

    public static readonly Error NotConfigured = new(ErrorType.Unavailable, "spotify.not_configured",
        "Spotify isn't set up on this server.");
    public static readonly Error InvalidTicket = new(ErrorType.Unauthorized, "spotify.invalid_ticket",
        "This connect link expired. Start again from TuneUp.");
    public static readonly Error InvalidFlow = new(ErrorType.Validation, "spotify.invalid_flow",
        "The Spotify sign-in didn't match a request from this browser. Please try again.");
    public static readonly Error AccessDenied = new(ErrorType.Validation, "spotify.access_denied",
        "Spotify access wasn't granted.");
    public static readonly Error ExchangeFailed = new(ErrorType.Unavailable, "spotify.exchange_failed",
        "Couldn't complete the Spotify connection. Please try again.");

    private sealed record FlowData(Guid UserId, string State, string CodeVerifier);

    public Result<string> CreateConnectTicket(Guid userId)
    {
        if (!spotify.IsConfigured)
        {
            return NotConfigured;
        }

        return sealer.Seal(TicketPurpose, userId.ToString(), TicketLifetime);
    }

    public Result<SpotifyAuthorizationStart> BeginAuthorization(string? ticket)
    {
        if (!spotify.IsConfigured)
        {
            return NotConfigured;
        }

        if (string.IsNullOrEmpty(ticket)
            || !sealer.TryUnseal(TicketPurpose, ticket, out var userIdText)
            || !Guid.TryParse(userIdText, out var userId))
        {
            return InvalidTicket;
        }

        var state = RandomToken(32);
        var codeVerifier = RandomToken(64);
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        var flowState = sealer.Seal(FlowPurpose, JsonSerializer.Serialize(new FlowData(userId, state, codeVerifier)), FlowLifetime);

        return new SpotifyAuthorizationStart(spotify.BuildAuthorizeUrl(state, codeChallenge), flowState);
    }

    public async Task<Result<Guid>> CompleteAuthorizationAsync(
        string? flowState, string? state, string? code, string? error, CancellationToken cancellationToken = default)
    {
        if (!spotify.IsConfigured)
        {
            return NotConfigured;
        }

        if (string.IsNullOrEmpty(flowState)
            || !sealer.TryUnseal(FlowPurpose, flowState, out var flowJson)
            || JsonSerializer.Deserialize<FlowData>(flowJson) is not { } flow
            || string.IsNullOrEmpty(state)
            || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(state), Encoding.ASCII.GetBytes(flow.State)))
        {
            return InvalidFlow;
        }

        // The user pressed "Cancel" on Spotify's consent page (error=access_denied), or Spotify reported another error.
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
        {
            return AccessDenied;
        }

        var tokens = await spotify.ExchangeCodeAsync(code, flow.CodeVerifier, cancellationToken);
        if (tokens?.RefreshToken is null)
        {
            return ExchangeFailed;
        }

        var profile = await spotify.GetProfileAsync(tokens.AccessToken, cancellationToken);
        if (profile is null)
        {
            return ExchangeFailed;
        }

        var now = timeProvider.GetUtcNow();
        var accessTokenEncrypted = sealer.Seal(TokenPurpose, tokens.AccessToken);
        var refreshTokenEncrypted = sealer.Seal(TokenPurpose, tokens.RefreshToken);
        var expiresAt = now.Add(tokens.ExpiresIn);

        var account = await accounts.GetAsync(flow.UserId, MusicProvider.Spotify, cancellationToken);
        if (account is null)
        {
            account = ExternalAccount.Connect(flow.UserId, MusicProvider.Spotify, profile.Id, profile.DisplayName,
                accessTokenEncrypted, refreshTokenEncrypted, expiresAt, tokens.Scope, now);
            accounts.Add(account);
        }
        else
        {
            account.Reconnect(profile.Id, profile.DisplayName, accessTokenEncrypted, refreshTokenEncrypted, expiresAt, tokens.Scope, now);
        }

        await accounts.SaveChangesAsync(cancellationToken);

        return flow.UserId;
    }

    public async Task<SpotifyStatusDto> GetStatusAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetAsync(userId, MusicProvider.Spotify, cancellationToken);
        if (account is null)
        {
            return new SpotifyStatusDto(spotify.IsConfigured, false, null, null, null, null, null);
        }

        var lastSync = await syncRuns.GetLatestAsync(userId, MusicProvider.Spotify, cancellationToken);
        return new SpotifyStatusDto(spotify.IsConfigured, true, account.ExternalUserId, account.ExternalDisplayName,
            account.ConnectedAt, account.LastSyncAt, lastSync is null ? null : SyncRunDto.From(lastSync));
    }

    public async Task DisconnectAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetAsync(userId, MusicProvider.Spotify, cancellationToken);
        if (account is null)
        {
            return;
        }

        accounts.Remove(account);
        await accounts.SaveChangesAsync(cancellationToken);
    }

    private static string RandomToken(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
