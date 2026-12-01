using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Time.Testing;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Infrastructure.Security;

namespace TuneUp.UnitTests.Integrations;

public class SpotifyConnectionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeSpotifyAuthClient _spotify = new();
    private readonly InMemoryExternalAccountRepository _accounts = new();
    // Real encryption with throwaway in-memory keys.
    private readonly DataSealer _sealer = new(new EphemeralDataProtectionProvider());
    private readonly SpotifyConnectionService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public SpotifyConnectionServiceTests()
    {
        _sut = new SpotifyConnectionService(_spotify, _accounts, new InMemorySyncRunRepository(), _sealer, new FakeTimeProvider(Now));
    }

    private SpotifyAuthorizationStart Begin() =>
        _sut.BeginAuthorization(_sut.CreateConnectTicket(_userId).Value).Value;

    // ---- Configuration ----

    [Fact]
    public void WhenNotConfigured_CannotStart()
    {
        _spotify.IsConfigured = false;

        Assert.Equal(SpotifyConnectionService.NotConfigured, _sut.CreateConnectTicket(_userId).Error);
    }

    // ---- Starting the flow ----

    [Fact]
    public async Task Begin_UsesPkceS256ChallengeOfTheVerifier()
    {
        var start = Begin();
        await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, "good-code", null);

        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(_spotify.LastCodeVerifier!)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, _spotify.LastCodeChallenge);
    }

    [Fact]
    public void Begin_GeneratesFreshStateEachTime()
    {
        Begin();
        var first = _spotify.LastState;
        Begin();

        Assert.NotEqual(first, _spotify.LastState);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-ticket")]
    public void Begin_WithInvalidTicket_Fails(string? ticket)
    {
        Assert.Equal(SpotifyConnectionService.InvalidTicket, _sut.BeginAuthorization(ticket).Error);
    }

    [Fact]
    public void Begin_RejectsValueSealedForAnotherPurpose()
    {
        // A token sealed for storage must never work as a connect ticket.
        var notATicket = _sealer.Seal(SpotifyConnectionService.TokenPurpose, _userId.ToString());

        Assert.Equal(SpotifyConnectionService.InvalidTicket, _sut.BeginAuthorization(notATicket).Error);
    }

    // ---- Completing the flow ----

    [Fact]
    public async Task Complete_HappyPath_StoresAccountWithEncryptedTokens()
    {
        var start = Begin();

        var result = await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, "good-code", null);

        Assert.True(result.IsSuccess);
        Assert.Equal(_userId, result.Value);
        var account = Assert.Single(_accounts.Accounts);
        Assert.Equal(_userId, account.UserId);
        Assert.Equal("Demo Bassist", account.ExternalDisplayName);
        Assert.Equal("spotify-user-1", account.ExternalUserId);
        Assert.Equal(Now.AddHours(1), account.TokenExpiresAt);
        // Stored encrypted, and decryptable only with the token purpose.
        Assert.NotEqual("access-123", account.AccessTokenEncrypted);
        Assert.True(_sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.RefreshTokenEncrypted, out var refresh));
        Assert.Equal("refresh-456", refresh);
    }

    [Fact]
    public async Task Complete_WithMismatchedState_Fails()
    {
        var start = Begin();

        var result = await _sut.CompleteAuthorizationAsync(start.FlowState, "attacker-state", "good-code", null);

        Assert.Equal(SpotifyConnectionService.InvalidFlow, result.Error);
        Assert.Empty(_accounts.Accounts);
    }

    [Fact]
    public async Task Complete_WithoutFlowCookie_Fails()
    {
        Begin();

        var result = await _sut.CompleteAuthorizationAsync(null, _spotify.LastState, "good-code", null);

        Assert.Equal(SpotifyConnectionService.InvalidFlow, result.Error);
    }

    [Fact]
    public async Task Complete_WhenUserDeniesAccess_ReturnsAccessDenied()
    {
        var start = Begin();

        var result = await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, null, "access_denied");

        Assert.Equal(SpotifyConnectionService.AccessDenied, result.Error);
        Assert.Empty(_accounts.Accounts);
    }

    [Fact]
    public async Task Complete_WhenCodeExchangeFails_ReturnsExchangeFailed()
    {
        var start = Begin();

        var result = await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, "expired-code", null);

        Assert.Equal(SpotifyConnectionService.ExchangeFailed, result.Error);
    }

    [Fact]
    public async Task Complete_WhenProfileUnavailable_ReturnsExchangeFailed()
    {
        // e.g. the Spotify user isn't on the Development Mode allowlist, so /me returns 403.
        _spotify.Profile = null;
        var start = Begin();

        var result = await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, "good-code", null);

        Assert.Equal(SpotifyConnectionService.ExchangeFailed, result.Error);
        Assert.Empty(_accounts.Accounts);
    }

    [Fact]
    public async Task Complete_Twice_UpdatesTheSameAccount()
    {
        var first = Begin();
        await _sut.CompleteAuthorizationAsync(first.FlowState, _spotify.LastState, "good-code", null);
        _spotify.Profile = new("spotify-user-1", "Renamed");

        var second = Begin();
        await _sut.CompleteAuthorizationAsync(second.FlowState, _spotify.LastState, "good-code", null);

        var account = Assert.Single(_accounts.Accounts);
        Assert.Equal("Renamed", account.ExternalDisplayName);
    }

    // ---- Status / disconnect ----

    [Fact]
    public async Task Status_BeforeConnecting_IsNotConnected()
    {
        var status = await _sut.GetStatusAsync(_userId);

        Assert.True(status.Configured);
        Assert.False(status.Connected);
    }

    [Fact]
    public async Task Disconnect_RemovesAccount()
    {
        var start = Begin();
        await _sut.CompleteAuthorizationAsync(start.FlowState, _spotify.LastState, "good-code", null);

        await _sut.DisconnectAsync(_userId);

        Assert.Empty(_accounts.Accounts);
        Assert.False((await _sut.GetStatusAsync(_userId)).Connected);
    }
}
