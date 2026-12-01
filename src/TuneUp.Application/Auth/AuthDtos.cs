using System.ComponentModel.DataAnnotations;
using TuneUp.Domain.Users;

namespace TuneUp.Application.Auth;

public sealed record RegisterRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MinLength(AuthRules.MinPasswordLength), MaxLength(AuthRules.MaxPasswordLength)] string Password,
    [Required, MaxLength(100)] string DisplayName);

public sealed record LoginRequest(
    [Required] string Email,
    [Required] string Password);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string Role)
{
    public static UserDto FromUser(User user) =>
        new(user.Id, user.Email, user.DisplayName, user.Role.ToString());
}

/// <summary>What the client receives in the response body. The refresh token is deliberately not here.</summary>
public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

/// <summary>
/// Result of a successful sign-in or refresh. The API puts <see cref="Response"/> in the body
/// and the refresh token in an HttpOnly cookie, where page scripts cannot read it.
/// </summary>
public sealed record AuthSession(AuthResponse Response, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public static class AuthRules
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;
}
