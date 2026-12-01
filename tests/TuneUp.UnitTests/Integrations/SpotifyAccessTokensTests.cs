using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Time.Testing;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Domain.Integrations;
using TuneUp.Infrastructure.Security;

namespace TuneUp.UnitTests.Integrations;

public class SpotifyAccessTokensTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeSpotifyAuthClient _spotify = new();
    private readonly InMemoryExternalAccountRepository _accounts = new();
    private readonly DataSealer _sealer = new(new EphemeralDataProtectionProvider());
    private readonly FakeTimeProvider _time = new(Now);
    private readonly SpotifyAccessTokens _sut;

    public SpotifyAccessTokensTests()
    {
        _sut = new SpotifyAccessTokens(_spotify, _accounts, _sealer, _time);
    }

    private ExternalAccount Account(DateTimeOffset expiresAt)
    {
        var account = ExternalAccount.Connect(Guid.NewGuid(), MusicProvider.Spotify, "spotify-user", "Demo",
            _sealer.Seal(SpotifyConnectionService.TokenPurpose, "access-old"),
            _sealer.Seal(SpotifyConnectionService.TokenPurpose, "refresh-old"),
            expiresAt, "user-top-read", Now);
        _accounts.Add(account);
        return account;
    }

    [Fact]
    public async Task ValidToken_IsReturnedWithoutRefreshing()
    {
        var account = Account(Now.AddMinutes(30));

        var result = await _sut.GetAsync(account);

        Assert.Equal("access-old", result.Value);
        Assert.Equal(0, _spotify.RefreshCalls);
    }

    [Fact]
    public async Task TokenAboutToExpire_IsRefreshedAndStoredEncrypted()
    {
        var account = Account(Now.AddMinutes(2));

        var result = await _sut.GetAsync(account);

        Assert.Equal("access-new", result.Value);
        Assert.Equal(1, _spotify.RefreshCalls);
        Assert.Equal(Now.AddHours(1), account.TokenExpiresAt);
        Assert.True(_sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.AccessTokenEncrypted, out var stored));
        Assert.Equal("access-new", stored);
    }

    [Fact]
    public async Task RefreshWithoutNewRefreshToken_KeepsTheOldOne()
    {
        var account = Account(Now.AddMinutes(-5));

        await _sut.GetAsync(account);

        Assert.True(_sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.RefreshTokenEncrypted, out var refresh));
        Assert.Equal("refresh-old", refresh);
    }

    [Fact]
    public async Task RotatedRefreshToken_IsStored()
    {
        _spotify.RefreshResult = new("access-new", "refresh-new", TimeSpan.FromHours(1), "user-top-read");
        var account = Account(Now.AddMinutes(-5));

        await _sut.GetAsync(account);

        Assert.True(_sealer.TryUnseal(SpotifyConnectionService.TokenPurpose, account.RefreshTokenEncrypted, out var refresh));
        Assert.Equal("refresh-new", refresh);
    }

    [Fact]
    public async Task RefreshRefused_AsksToReconnect()
    {
        _spotify.RefreshResult = null;
        var account = Account(Now.AddMinutes(-5));

        var result = await _sut.GetAsync(account);

        Assert.Equal(SpotifyAccessTokens.ReconnectRequired, result.Error);
    }
}
