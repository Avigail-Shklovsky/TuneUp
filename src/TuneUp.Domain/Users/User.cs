namespace TuneUp.Domain.Users;

public class User
{
    public Guid Id { get; private set; }

    /// <summary>Stored trimmed and lower-cased, so lookups and the unique index are case-insensitive.</summary>
    public string Email { get; private set; } = null!;

    public string PasswordHash { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // Required by EF Core.
    private User() { }

    public static User Create(string email, string displayName, DateTimeOffset now)
    {
        return new User
        {
            Id = Guid.CreateVersion7(now),
            Email = NormalizeEmail(email),
            DisplayName = displayName.Trim(),
            Role = UserRole.User,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>
    /// The hash is computed outside the domain (it needs a hashing service), then assigned here.
    /// </summary>
    public void SetPasswordHash(string passwordHash, DateTimeOffset now)
    {
        PasswordHash = passwordHash;
        UpdatedAt = now;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
