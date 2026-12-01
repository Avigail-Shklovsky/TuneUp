using TuneUp.Infrastructure.Auth;

namespace TuneUp.UnitTests.Auth;

public class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void Hash_DoesNotContainPlainPassword()
    {
        var hash = _hasher.Hash("Sup3rSecret!");

        Assert.DoesNotContain("Sup3rSecret!", hash);
    }

    [Fact]
    public void Hash_SamePasswordTwice_ProducesDifferentHashes()
    {
        // Random salt per hash: identical passwords must not be recognizable in the database.
        Assert.NotEqual(_hasher.Hash("Sup3rSecret!"), _hasher.Hash("Sup3rSecret!"));
    }

    [Fact]
    public void Verify_WithCorrectPassword_ReturnsTrue()
    {
        var hash = _hasher.Hash("Sup3rSecret!");

        Assert.True(_hasher.Verify(hash, "Sup3rSecret!"));
    }

    [Fact]
    public void Verify_WithWrongPassword_ReturnsFalse()
    {
        var hash = _hasher.Hash("Sup3rSecret!");

        Assert.False(_hasher.Verify(hash, "sup3rsecret!"));
    }

    [Fact]
    public void Verify_WithNullHash_ReturnsFalse()
    {
        Assert.False(_hasher.Verify(null, "Sup3rSecret!"));
    }
}
