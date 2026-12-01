using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Music;
using TuneUp.Domain.Users;

namespace TuneUp.Infrastructure.Persistence.Configurations;

// ---- Catalog ----

public class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder)
    {
        builder.ToTable("Genres");
        builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(g => g.Name).IsUnique();
    }
}

public class ArtistConfiguration : IEntityTypeConfiguration<Artist>
{
    public void Configure(EntityTypeBuilder<Artist> builder)
    {
        builder.ToTable("Artists");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.ExternalId).HasMaxLength(64).IsRequired();
        builder.HasIndex(a => a.ExternalId).IsUnique();
        builder.Property(a => a.Name).HasMaxLength(300).IsRequired();
        builder.Property(a => a.ImageUrl).HasMaxLength(500);

        builder.HasMany(a => a.Genres)
            .WithMany()
            .UsingEntity("ArtistGenres");
    }
}

public class AlbumConfiguration : IEntityTypeConfiguration<Album>
{
    public void Configure(EntityTypeBuilder<Album> builder)
    {
        builder.ToTable("Albums");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.ExternalId).HasMaxLength(64).IsRequired();
        builder.HasIndex(a => a.ExternalId).IsUnique();
        builder.Property(a => a.Name).HasMaxLength(300).IsRequired();
        builder.Property(a => a.ImageUrl).HasMaxLength(500);
        builder.Property(a => a.ReleaseDate).HasMaxLength(10);
    }
}

public class TrackConfiguration : IEntityTypeConfiguration<Track>
{
    public void Configure(EntityTypeBuilder<Track> builder)
    {
        builder.ToTable("Tracks");
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.ExternalId).HasMaxLength(64).IsRequired();
        builder.HasIndex(t => t.ExternalId).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(300).IsRequired();

        builder.HasOne(t => t.Album)
            .WithMany()
            .HasForeignKey(t => t.AlbumId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(t => t.Artists)
            .WithOne()
            .HasForeignKey(ta => ta.TrackId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class TrackArtistConfiguration : IEntityTypeConfiguration<TrackArtist>
{
    public void Configure(EntityTypeBuilder<TrackArtist> builder)
    {
        builder.ToTable("TrackArtists");
        builder.HasKey(ta => new { ta.TrackId, ta.ArtistId });
        builder.HasOne(ta => ta.Artist)
            .WithMany()
            .HasForeignKey(ta => ta.ArtistId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

// ---- Per-user listening data ----

public class UserTopArtistConfiguration : IEntityTypeConfiguration<UserTopArtist>
{
    public void Configure(EntityTypeBuilder<UserTopArtist> builder)
    {
        builder.ToTable("UserTopArtists");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TimeRange).HasConversion<string>().HasMaxLength(20);
        // One ranking per user, range and day.
        builder.HasIndex(x => new { x.UserId, x.TimeRange, x.SnapshotDate, x.Rank }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Artist).WithMany().HasForeignKey(x => x.ArtistId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class UserTopTrackConfiguration : IEntityTypeConfiguration<UserTopTrack>
{
    public void Configure(EntityTypeBuilder<UserTopTrack> builder)
    {
        builder.ToTable("UserTopTracks");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TimeRange).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(x => new { x.UserId, x.TimeRange, x.SnapshotDate, x.Rank }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SavedTrackConfiguration : IEntityTypeConfiguration<SavedTrack>
{
    public void Configure(EntityTypeBuilder<SavedTrack> builder)
    {
        builder.ToTable("SavedTracks");
        builder.HasKey(x => new { x.UserId, x.TrackId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PlayEventConfiguration : IEntityTypeConfiguration<PlayEvent>
{
    public void Configure(EntityTypeBuilder<PlayEvent> builder)
    {
        builder.ToTable("PlayHistory");
        builder.HasIndex(x => new { x.UserId, x.PlayedAt }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PlaylistConfiguration : IEntityTypeConfiguration<Playlist>
{
    public void Configure(EntityTypeBuilder<Playlist> builder)
    {
        builder.ToTable("Playlists");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.ExternalId).HasMaxLength(64).IsRequired();
        builder.HasIndex(p => new { p.UserId, p.ExternalId }).IsUnique();
        builder.Property(p => p.Name).HasMaxLength(300).IsRequired();
        builder.Property(p => p.ImageUrl).HasMaxLength(500);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(p => p.Tracks)
            .WithOne()
            .HasForeignKey(pt => pt.PlaylistId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class PlaylistTrackConfiguration : IEntityTypeConfiguration<PlaylistTrack>
{
    public void Configure(EntityTypeBuilder<PlaylistTrack> builder)
    {
        builder.ToTable("PlaylistTracks");
        builder.HasKey(pt => new { pt.PlaylistId, pt.Position });
        // NoAction: Tracks are shared; deleting a track (rare) shouldn't cascade through two paths.
        builder.HasOne<Track>().WithMany().HasForeignKey(pt => pt.TrackId).OnDelete(DeleteBehavior.NoAction);
    }
}

// ---- Sync history ----

public class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.ToTable("SyncHistory");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Provider).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Error).HasMaxLength(500);
        builder.HasIndex(r => new { r.UserId, r.Provider, r.RequestedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
