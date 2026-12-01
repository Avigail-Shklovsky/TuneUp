using Microsoft.Extensions.Time.Testing;
using TuneUp.Application.Auth;

namespace TuneUp.UnitTests.Auth;

public class AuthServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryUserRepository _users = new();
    private readonly InMemoryRefreshTokenRepository _refreshTokens = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(_users, _refreshTokens, new FakePasswordHasher(), new FakeTokenService(), _time);
    }

    private async Task<AuthSession> RegisterAsync(string email = "bassist@example.com")
    {
        var result = await _sut.RegisterAsync(new RegisterRequest(email, "Sup3rSecret!", "Bass Player"));
        return result.Value;
    }

    // ---- Register ----

    [Fact]
    public async Task Register_WithNewEmail_CreatesUserAndReturnsTokens()
    {
        var result = await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_users.Users);
        Assert.Equal("bassist@example.com", user.Email);
        Assert.Equal("Bass Player", user.DisplayName);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Equal($"token-for:{user.Id}", result.Value.Response.AccessToken);
        Assert.Equal(user.Id, result.Value.Response.User.Id);
        Assert.False(string.IsNullOrEmpty(result.Value.RefreshToken));
    }

    [Fact]
    public async Task Register_StoresHashNotPlainPassword()
    {
        await RegisterAsync();

        Assert.Equal("hashed:Sup3rSecret!", _users.Users[0].PasswordHash);
    }

    [Fact]
    public async Task Register_NormalizesEmailAndTrimsDisplayName()
    {
        await _sut.RegisterAsync(new RegisterRequest("  Bassist@Example.COM ", "Sup3rSecret!", "  Bass Player  "));

        var user = Assert.Single(_users.Users);
        Assert.Equal("bassist@example.com", user.Email);
        Assert.Equal("Bass Player", user.DisplayName);
    }

    [Fact]
    public async Task Register_WithExistingEmailInDifferentCase_ReturnsEmailTaken()
    {
        await RegisterAsync("bassist@example.com");

        var result = await _sut.RegisterAsync(new RegisterRequest("BASSIST@example.com", "Another1!", "Second"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AuthService.EmailTaken, result.Error);
        Assert.Single(_users.Users);
    }

    [Fact]
    public async Task Register_WhenEmailIsTakenConcurrently_ReturnsEmailTaken()
    {
        _users.SimulateConcurrentInsert = true;

        var result = await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

        Assert.Equal(AuthService.EmailTaken, result.Error);
    }

    [Fact]
    public async Task Register_WithWhitespaceDisplayName_ReturnsValidationError()
    {
        var result = await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "   "));

        Assert.Equal(AuthService.DisplayNameRequired, result.Error);
        Assert.Empty(_users.Users);
    }

    // ---- Login ----

    [Fact]
    public async Task Login_WithCorrectPassword_ReturnsTokens()
    {
        await RegisterAsync();

        var result = await _sut.LoginAsync(new LoginRequest("Bassist@Example.com", "Sup3rSecret!"));

        Assert.True(result.IsSuccess);
        Assert.Equal("bassist@example.com", result.Value.Response.User.Email);
    }

    [Fact]
    public async Task Login_StoresOnlyHashOfRefreshToken()
    {
        await RegisterAsync();

        var session = (await _sut.LoginAsync(new LoginRequest("bassist@example.com", "Sup3rSecret!"))).Value;

        Assert.DoesNotContain(_refreshTokens.Tokens, t => t.TokenHash == session.RefreshToken);
        Assert.Contains(_refreshTokens.Tokens, t => t.TokenHash == $"hash:{session.RefreshToken}");
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsInvalidCredentials()
    {
        await RegisterAsync();

        var result = await _sut.LoginAsync(new LoginRequest("bassist@example.com", "wrong-password"));

        Assert.Equal(AuthService.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsSameErrorAsWrongPassword()
    {
        var result = await _sut.LoginAsync(new LoginRequest("nobody@example.com", "Sup3rSecret!"));

        Assert.Equal(AuthService.InvalidCredentials, result.Error);
    }

    // ---- Refresh ----

    [Fact]
    public async Task Refresh_WithValidToken_ReturnsNewTokensAndRevokesOldOne()
    {
        var session = await RegisterAsync();

        var result = await _sut.RefreshAsync(session.RefreshToken);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(session.RefreshToken, result.Value.RefreshToken);
        var old = _refreshTokens.Tokens.Single(t => t.TokenHash == $"hash:{session.RefreshToken}");
        var next = _refreshTokens.Tokens.Single(t => t.TokenHash == $"hash:{result.Value.RefreshToken}");
        Assert.True(old.IsRevoked);
        Assert.Equal(next.Id, old.ReplacedByTokenId);
        Assert.Equal(old.FamilyId, next.FamilyId);
        Assert.True(next.IsActive(Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("never-issued")]
    public async Task Refresh_WithMissingOrUnknownToken_ReturnsInvalidRefreshToken(string? token)
    {
        var result = await _sut.RefreshAsync(token);

        Assert.Equal(AuthService.InvalidRefreshToken, result.Error);
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_ReturnsInvalidRefreshToken()
    {
        var session = await RegisterAsync();
        _time.Advance(TimeSpan.FromDays(15));

        var result = await _sut.RefreshAsync(session.RefreshToken);

        Assert.Equal(AuthService.InvalidRefreshToken, result.Error);
    }

    [Fact]
    public async Task Refresh_ReusingRotatedToken_RevokesWholeFamily()
    {
        var first = await RegisterAsync();
        var second = (await _sut.RefreshAsync(first.RefreshToken)).Value;

        // Someone replays the first (already rotated) token, e.g. an attacker who stole it.
        var replay = await _sut.RefreshAsync(first.RefreshToken);

        Assert.Equal(AuthService.InvalidRefreshToken, replay.Error);
        // The legitimate latest token is now dead too, forcing a fresh login.
        var afterReplay = await _sut.RefreshAsync(second.RefreshToken);
        Assert.Equal(AuthService.InvalidRefreshToken, afterReplay.Error);
    }

    [Fact]
    public async Task Refresh_ReuseDetection_DoesNotAffectOtherSessions()
    {
        var laptop = await RegisterAsync();
        var phone = (await _sut.LoginAsync(new LoginRequest("bassist@example.com", "Sup3rSecret!"))).Value;
        await _sut.RefreshAsync(laptop.RefreshToken);

        await _sut.RefreshAsync(laptop.RefreshToken); // replay on the laptop's family

        Assert.True((await _sut.RefreshAsync(phone.RefreshToken)).IsSuccess);
    }

    [Fact]
    public async Task Refresh_WhenConcurrentRefreshWins_ReturnsInvalidRefreshToken()
    {
        var session = await RegisterAsync();
        _refreshTokens.SimulateConcurrencyConflict = true;

        var result = await _sut.RefreshAsync(session.RefreshToken);

        Assert.Equal(AuthService.InvalidRefreshToken, result.Error);
    }

    // ---- Logout ----

    [Fact]
    public async Task Logout_RevokesSessionSoRefreshFails()
    {
        var session = await RegisterAsync();

        await _sut.LogoutAsync(session.RefreshToken);

        Assert.Equal(AuthService.InvalidRefreshToken, (await _sut.RefreshAsync(session.RefreshToken)).Error);
    }

    [Fact]
    public async Task Logout_WithUnknownOrMissingToken_DoesNothing()
    {
        await _sut.LogoutAsync(null);
        await _sut.LogoutAsync("never-issued");

        Assert.Empty(_refreshTokens.Tokens);
    }

    // ---- Current user ----

    [Fact]
    public async Task GetCurrentUser_WithUnknownId_ReturnsNotFound()
    {
        var result = await _sut.GetCurrentUserAsync(Guid.NewGuid());

        Assert.Equal(AuthService.UserNotFound, result.Error);
    }
}
