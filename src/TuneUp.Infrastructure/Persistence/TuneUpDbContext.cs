using Microsoft.EntityFrameworkCore;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Music;
using TuneUp.Domain.Users;

namespace TuneUp.Infrastructure.Persistence;

public class TuneUpDbContext(DbContextOptions<TuneUpDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ExternalAccount> ExternalAccounts => Set<ExternalAccount>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    // Catalog
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Artist> Artists => Set<Artist>();
    public DbSet<Album> Albums => Set<Album>();
    public DbSet<Track> Tracks => Set<Track>();

    // Per-user listening data
    public DbSet<UserTopArtist> UserTopArtists => Set<UserTopArtist>();
    public DbSet<UserTopTrack> UserTopTracks => Set<UserTopTrack>();
    public DbSet<SavedTrack> SavedTracks => Set<SavedTrack>();
    public DbSet<PlayEvent> PlayHistory => Set<PlayEvent>();
    public DbSet<Playlist> Playlists => Set<Playlist>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity's mapping lives in its own file under Persistence/Configurations.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TuneUpDbContext).Assembly);
    }
}
