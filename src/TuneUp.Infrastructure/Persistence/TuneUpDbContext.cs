using Microsoft.EntityFrameworkCore;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Users;

namespace TuneUp.Infrastructure.Persistence;

public class TuneUpDbContext(DbContextOptions<TuneUpDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ExternalAccount> ExternalAccounts => Set<ExternalAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity's mapping lives in its own file under Persistence/Configurations.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TuneUpDbContext).Assembly);
    }
}
