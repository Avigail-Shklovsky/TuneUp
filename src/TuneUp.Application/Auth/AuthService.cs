using TuneUp.Application.Common;
using TuneUp.Domain.Users;

namespace TuneUp.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthSession>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default);
    Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);
    Task<Result<UserDto>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    TimeProvider timeProvider) : IAuthService
{
    public static readonly Error EmailTaken =
        new(ErrorType.Conflict, "auth.email_taken", "An account with this email already exists.");

    // Same error for "no such user" and "wrong password", so the API does not reveal which emails are registered.
    public static readonly Error InvalidCredentials =
        new(ErrorType.Unauthorized, "auth.invalid_credentials", "Email or password is incorrect.");

    public static readonly Error InvalidRefreshToken =
        new(ErrorType.Unauthorized, "auth.invalid_refresh_token", "Session expired. Please sign in again.");

    public static readonly Error UserNotFound =
        new(ErrorType.NotFound, "auth.user_not_found", "User not found.");

    public static readonly Error DisplayNameRequired =
        new(ErrorType.Validation, "auth.display_name_required", "Display name is required.");

    public async Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return DisplayNameRequired;
        }

        var email = User.NormalizeEmail(request.Email);
        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return EmailTaken;
        }

        var now = timeProvider.GetUtcNow();
        var user = User.Create(email, request.DisplayName, now);
        user.SetPasswordHash(passwordHasher.Hash(request.Password), now);

        if (!await users.TryAddAsync(user, cancellationToken))
        {
            // Another request registered the same email between our check and the insert.
            return EmailTaken;
        }

        return await StartSessionAsync(user, cancellationToken);
    }

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByEmailAsync(User.NormalizeEmail(request.Email), cancellationToken);
        if (!passwordHasher.Verify(user?.PasswordHash, request.Password) || user is null)
        {
            return InvalidCredentials;
        }

        return await StartSessionAsync(user, cancellationToken);
    }

    public async Task<Result<AuthSession>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return InvalidRefreshToken;
        }

        var now = timeProvider.GetUtcNow();
        var current = await refreshTokens.GetByHashAsync(tokenService.HashRefreshToken(refreshToken), cancellationToken);
        if (current is null)
        {
            return InvalidRefreshToken;
        }

        if (current.IsRevoked)
        {
            // A token that was already rotated is being used again. Either the legitimate client or an attacker
            // holds a stolen copy, and we can't tell which, so end the whole session family.
            await RevokeFamilyAsync(current.FamilyId, now, cancellationToken);
            return InvalidRefreshToken;
        }

        if (!current.IsActive(now))
        {
            return InvalidRefreshToken;
        }

        var user = await users.GetByIdAsync(current.UserId, cancellationToken);
        if (user is null)
        {
            return InvalidRefreshToken;
        }

        var newRefreshToken = tokenService.GenerateRefreshToken();
        var next = current.Rotate(tokenService.HashRefreshToken(newRefreshToken), now, tokenService.RefreshTokenLifetime);
        refreshTokens.Add(next);

        if (!await refreshTokens.TrySaveChangesAsync(cancellationToken))
        {
            // The same token was refreshed concurrently and the other request won.
            return InvalidRefreshToken;
        }

        return CreateSession(user, newRefreshToken, next.ExpiresAt);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return;
        }

        var token = await refreshTokens.GetByHashAsync(tokenService.HashRefreshToken(refreshToken), cancellationToken);
        if (token is null)
        {
            return;
        }

        await RevokeFamilyAsync(token.FamilyId, timeProvider.GetUtcNow(), cancellationToken);
    }

    public async Task<Result<UserDto>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return user is null ? UserNotFound : UserDto.FromUser(user);
    }

    private async Task<AuthSession> StartSessionAsync(User user, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var refreshToken = tokenService.GenerateRefreshToken();
        var stored = RefreshToken.Create(user.Id, tokenService.HashRefreshToken(refreshToken), now, tokenService.RefreshTokenLifetime);

        refreshTokens.Add(stored);
        await refreshTokens.TrySaveChangesAsync(cancellationToken);

        return CreateSession(user, refreshToken, stored.ExpiresAt);
    }

    private AuthSession CreateSession(User user, string refreshToken, DateTimeOffset refreshTokenExpiresAt)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var response = new AuthResponse(accessToken.Token, accessToken.ExpiresAt, UserDto.FromUser(user));
        return new AuthSession(response, refreshToken, refreshTokenExpiresAt);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await refreshTokens.GetActiveByFamilyAsync(familyId, now, cancellationToken);
        foreach (var token in active)
        {
            token.Revoke(now);
        }

        // A concurrency conflict here means another request already changed these tokens; either way they end up revoked.
        await refreshTokens.TrySaveChangesAsync(cancellationToken);
    }
}
