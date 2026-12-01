using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TuneUp.Api.Common;
using TuneUp.Api.Integrations;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Application.Integrations.Sync;
using TuneUp.Infrastructure.Integrations.Spotify;

namespace TuneUp.Api.Controllers;

/// <summary>
/// Connecting a TuneUp account to Spotify. See <see cref="SpotifyConnectionService"/> for the full flow.
///
/// Why a ticket: Spotify only accepts a loopback-IP redirect in development (127.0.0.1), while the app runs on localhost.
/// Cookies don't cross between those hosts, so the browser starts the flow on the redirect's host
/// (/connect), carrying a short-lived ticket that says which signed-in user it is.
/// </summary>
[Route("api/integrations/spotify")]
public class SpotifyController(
    ISpotifyConnectionService spotify,
    ISpotifySyncService sync,
    IOptions<SpotifyOptions> spotifyOptions,
    IOptions<ClientOptions> clientOptions) : ApiControllerBase
{
    public sealed record ConnectLinkResponse(string Url);

    /// <summary>Step 1 (signed in): get the URL the browser should open to start connecting.</summary>
    [Authorize]
    [HttpPost("connect-link")]
    [ProducesResponseType<ConnectLinkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult CreateConnectLink()
    {
        var ticket = spotify.CreateConnectTicket(CurrentUserId);
        if (!ticket.IsSuccess)
        {
            return ToProblem(ticket.Error!);
        }

        // Same origin as the Spotify redirect URI, so the flow cookie set by /connect is sent back to /callback.
        var origin = new Uri(spotifyOptions.Value.RedirectUri!).GetLeftPart(UriPartial.Authority);
        var url = $"{origin}/api/integrations/spotify/connect?ticket={Uri.EscapeDataString(ticket.Value)}";
        return Ok(new ConnectLinkResponse(url));
    }

    /// <summary>Step 2 (browser navigation): set the flow cookie and redirect to Spotify's consent page.</summary>
    [HttpGet("connect")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public IActionResult Connect([FromQuery] string? ticket)
    {
        var start = spotify.BeginAuthorization(ticket);
        if (!start.IsSuccess)
        {
            return RedirectToClient(error: start.Error!.Code);
        }

        SpotifyFlowCookie.Write(Response, start.Value.FlowState, SpotifyConnectionService.FlowLifetime);
        return Redirect(start.Value.AuthorizeUrl);
    }

    /// <summary>Step 3 (redirect from Spotify): exchange the code, store the account, send the user back to the app.</summary>
    [HttpGet("callback")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> Callback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        var result = await spotify.CompleteAuthorizationAsync(SpotifyFlowCookie.Read(Request), state, code, error, cancellationToken);
        SpotifyFlowCookie.Clear(Response);

        if (!result.IsSuccess)
        {
            return RedirectToClient(error: result.Error!.Code);
        }

        // First import right away, in the background; the user lands back in the app while it runs.
        // If a sync is somehow already running, that's fine: it'll produce the same data.
        await sync.RequestSyncAsync(result.Value, cancellationToken);
        return RedirectToClient(error: null);
    }

    /// <summary>Queues an import of the user's Spotify data. Poll /status to follow it.</summary>
    [Authorize]
    [HttpPost("sync")]
    [ProducesResponseType<SyncRunDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Sync(CancellationToken cancellationToken)
    {
        var result = await sync.RequestSyncAsync(CurrentUserId, cancellationToken);
        return result.IsSuccess ? Accepted(result.Value) : ToProblem(result.Error!);
    }

    [Authorize]
    [HttpGet("status")]
    [ProducesResponseType<SpotifyStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken) =>
        Ok(await spotify.GetStatusAsync(CurrentUserId, cancellationToken));

    /// <summary>Forgets the Spotify connection and its tokens. Spotify access can also be removed at spotify.com/account/apps.</summary>
    [Authorize]
    [HttpDelete("disconnect")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Disconnect(CancellationToken cancellationToken)
    {
        await spotify.DisconnectAsync(CurrentUserId, cancellationToken);
        return NoContent();
    }

    /// <summary>Back to the app's home page with ?spotify=connected or ?spotify=error&amp;reason=…</summary>
    private RedirectResult RedirectToClient(string? error)
    {
        var query = error is null ? "spotify=connected" : $"spotify=error&reason={Uri.EscapeDataString(error)}";
        return Redirect(new Uri(clientOptions.Value.BaseUrl, $"?{query}").ToString());
    }
}
