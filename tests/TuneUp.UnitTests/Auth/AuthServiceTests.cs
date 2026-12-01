using Microsoft.Extensions.Time.Testing;
using TuneUp.Application.Auth;

namespace TuneUp.UnitTests.Auth;

public class AuthServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryUserRepository _users = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(_users, new FakePasswordHasher(), new FakeTokenService(), new FakeTimeProvider(Now));
    }

    [Fact]
    public async Task Register_WithNewEmail_CreatesUserAndReturnsToken()
    {
        var result = await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_users.Users);
        Assert.Equal("bassist@example.com", user.Email);
        Assert.Equal("Bass Player", user.DisplayName);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Equal($"token-for:{user.Id}", result.Value.AccessToken);
        Assert.Equal(user.Id, result.Value.User.Id);
    }

    [Fact]
    public async Task Register_StoresHashNotPlainPassword()
    {
        await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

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
        await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "First"));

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

    [Fact]
    public async Task Login_WithCorrectPassword_ReturnsToken()
    {
        await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

        var result = await _sut.LoginAsync(new LoginRequest("Bassist@Example.com", "Sup3rSecret!"));

        Assert.True(result.IsSuccess);
        Assert.Equal("bassist@example.com", result.Value.User.Email);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsInvalidCredentials()
    {
        await _sut.RegisterAsync(new RegisterRequest("bassist@example.com", "Sup3rSecret!", "Bass Player"));

        var result = await _sut.LoginAsync(new LoginRequest("bassist@example.com", "wrong-password"));

        Assert.Equal(AuthService.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsSameErrorAsWrongPassword()
    {
        var result = await _sut.LoginAsync(new LoginRequest("nobody@example.com", "Sup3rSecret!"));

        Assert.Equal(AuthService.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task GetCurrentUser_WithUnknownId_ReturnsNotFound()
    {
        var result = await _sut.GetCurrentUserAsync(Guid.NewGuid());

        Assert.Equal(AuthService.UserNotFound, result.Error);
    }
}
