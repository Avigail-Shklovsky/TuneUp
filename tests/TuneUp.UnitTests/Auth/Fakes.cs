using TuneUp.Application.Auth;
using TuneUp.Domain.Users;

namespace TuneUp.UnitTests.Auth;

internal sealed class InMemoryUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    /// <summary>Simulates another request inserting the same email between the existence check and the insert.</summary>
    public bool SimulateConcurrentInsert { get; set; }

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.FirstOrDefault(u => u.Email == normalizedEmail));

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Any(u => u.Email == normalizedEmail));

    public Task<bool> TryAddAsync(User user, CancellationToken cancellationToken = default)
    {
        if (SimulateConcurrentInsert || Users.Any(u => u.Email == user.Email))
        {
            return Task.FromResult(false);
        }

        Users.Add(user);
        return Task.FromResult(true);
    }
}

/// <summary>Readable, deterministic "hash" so tests can assert what was stored. Never use outside tests.</summary>
internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => $"hashed:{password}";

    public bool Verify(string? passwordHash, string providedPassword) =>
        passwordHash is not null && passwordHash == Hash(providedPassword);
}

internal sealed class FakeTokenService : ITokenService
{
    public AccessToken CreateAccessToken(User user) =>
        new($"token-for:{user.Id}", DateTimeOffset.UnixEpoch.AddHours(1));
}
