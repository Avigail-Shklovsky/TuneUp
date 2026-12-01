using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuneUp.Api.Auth;
using TuneUp.Api.Common;
using TuneUp.Application.Auth;

namespace TuneUp.Api.Controllers;

public class AuthController(IAuthService authService) : ApiControllerBase
{
    /// <summary>Creates an account and signs the new user in.</summary>
    [HttpPost("register")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error!);
        }

        return CreatedAtAction(nameof(Me), StartSession(result.Value));
    }

    [HttpPost("login")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken);
        return result.IsSuccess ? Ok(StartSession(result.Value)) : ToProblem(result.Error!);
    }

    /// <summary>
    /// Exchanges the refresh-token cookie for a new access token (and a new refresh token: they rotate).
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var result = await authService.RefreshAsync(RefreshTokenCookie.Read(Request), cancellationToken);
        if (!result.IsSuccess)
        {
            RefreshTokenCookie.Clear(Response);
            return ToProblem(result.Error!);
        }

        return Ok(StartSession(result.Value));
    }

    /// <summary>Ends the session: revokes the refresh token and removes its cookie. Always succeeds.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(RefreshTokenCookie.Read(Request), cancellationToken);
        RefreshTokenCookie.Clear(Response);
        return NoContent();
    }

    /// <summary>Returns the signed-in user. Requires a valid access token.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var result = await authService.GetCurrentUserAsync(CurrentUserId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    private AuthResponse StartSession(AuthSession session)
    {
        RefreshTokenCookie.Write(Response, session.RefreshToken, session.RefreshTokenExpiresAt);
        return session.Response;
    }
}
