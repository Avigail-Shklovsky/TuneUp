using TuneUp.Application.Common;
using TuneUp.Domain.Integrations;

namespace TuneUp.Application.Integrations.Spotify;

/// <summary>
/// Hands out a usable Spotify access token for a connected account.
/// Spotify access tokens live one hour; when one is about to expire it's refreshed and the new one is stored (encrypted).
/// </summary>
public sealed class SpotifyAccessTokens(
    ISpotifyAuthClient spotify,
    IExternalAccountRepository accounts,
    IDataSealer sealer,
    TimeProvider timeProvider)
{
    /// <summary>Refresh this long before expiry, so a token never runs out in the middle of a sync.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    public static readonly Error ReconnectRequired = new(ErrorType.Unauthorized, "spotify.reconnect_required",
        "Spotify access was removed or expired. Please reconnect Spotify.");

    public async Task<Result<string>> GetAsync(ExternalAccount account, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        if (account.TokenExpiresAt - now > RefreshMargin
            && sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.AccessTokenEncrypted, out var accessToken))
        {
            return accessToken;
        }

        if (!sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.RefreshTokenEncrypted, out var refreshToken))
        {
            // Can't decrypt (e.g. encryption keys were lost): the only way forward is connecting again.
            return ReconnectRequired;
        }

        var tokens = await spotify.RefreshAsync(refreshToken, cancellationToken);
        if (tokens is null)
        {
            return ReconnectRequired;
        }

        account.UpdateTokens(
            sealer.Seal(SpotifyConnectionService.TokenPurpose, tokens.AccessToken),
            // Spotify may rotate the refresh token; if it doesn't send one, the old one stays valid.
            tokens.RefreshToken is null ? null : sealer.Seal(SpotifyConnectionService.TokenPurpose, tokens.RefreshToken),
            now.Add(tokens.ExpiresIn));
        await accounts.SaveChangesAsync(cancellationToken);

        return tokens.AccessToken;
    }
}
