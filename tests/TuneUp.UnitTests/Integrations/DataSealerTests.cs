using Microsoft.AspNetCore.DataProtection;
using TuneUp.Infrastructure.Security;

namespace TuneUp.UnitTests.Integrations;

public class DataSealerTests
{
    private readonly DataSealer _sealer = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void SealThenUnseal_ReturnsOriginal()
    {
        var sealedValue = _sealer.Seal("p", "secret-token");

        Assert.DoesNotContain("secret-token", sealedValue);
        Assert.True(_sealer.TryUnseal("p", sealedValue, out var plain));
        Assert.Equal("secret-token", plain);
    }

    [Fact]
    public void TimeLimitedValue_UnsealsWhileValid()
    {
        var sealedValue = _sealer.Seal("p", "ticket", TimeSpan.FromMinutes(5));

        Assert.True(_sealer.TryUnseal("p", sealedValue, out var plain));
        Assert.Equal("ticket", plain);
    }

    [Fact]
    public void ExpiredValue_DoesNotUnseal()
    {
        var sealedValue = _sealer.Seal("p", "ticket", TimeSpan.FromMilliseconds(-1));

        Assert.False(_sealer.TryUnseal("p", sealedValue, out _));
    }

    [Fact]
    public void WrongPurpose_DoesNotUnseal()
    {
        var sealedValue = _sealer.Seal("tokens", "secret-token");

        Assert.False(_sealer.TryUnseal("tickets", sealedValue, out _));
    }

    [Fact]
    public void TamperedValue_DoesNotUnseal()
    {
        var sealedValue = _sealer.Seal("p", "secret-token");
        var tampered = sealedValue[..^3] + (sealedValue[^3] == 'A' ? "B" : "A") + sealedValue[^2..];

        Assert.False(_sealer.TryUnseal("p", tampered, out _));
    }
}
