using TuneUp.Application.Common;
using TuneUp.Domain.Users;

namespace TuneUp.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<Result<UserDto>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    TimeProvider timeProvider) : IAuthService
{
    public static readonly Error EmailTaken =
        new(ErrorType.Conflict, "auth.email_taken", "An account with this email already exists.");

    // Same error for "no such user" and "wrong password", so the API does not reveal which emails are registered.
    public static readonly Error InvalidCredentials =
        new(ErrorType.Unauthorized, "auth.invalid_credentials", "Email or password is incorrect.");

    public static readonly Error UserNotFound =
        new(ErrorType.NotFound, "auth.user_not_found", "User not found.");

    public static readonly Error DisplayNameRequired =
        new(ErrorType.Validation, "auth.display_name_required", "Display name is required.");

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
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

        return CreateAuthResponse(user);
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByEmailAsync(User.NormalizeEmail(request.Email), cancellationToken);
        if (!passwordHasher.Verify(user?.PasswordHash, request.Password) || user is null)
        {
            return InvalidCredentials;
        }

        return CreateAuthResponse(user);
    }

    public async Task<Result<UserDto>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return user is null ? UserNotFound : UserDto.FromUser(user);
    }

    private AuthResponse CreateAuthResponse(User user)
    {
        var token = tokenService.CreateAccessToken(user);
        return new AuthResponse(token.Token, token.ExpiresAt, UserDto.FromUser(user));
    }
}
