namespace TuneUp.Domain.Music;

// What a specific user listens to. Top lists are stored as dated snapshots, so taste can be compared over time.

public enum TopTimeRange
{
    /// <summary>About the last 4 weeks.</summary>
    ShortTerm,

    /// <summary>About the last 6 months.</summary>
    MediumTerm,

    /// <summary>About the last year.</summary>
    LongTerm,
}

public class UserTopArtist
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid ArtistId { get; private set; }
    public Artist? Artist { get; private set; }
    public TopTimeRange TimeRange { get; private set; }

    /// <summary>1 = most listened.</summary>
    public int Rank { get; private set; }

    public DateOnly SnapshotDate { get; private set; }

    private UserTopArtist() { }

    public static UserTopArtist Create(Guid userId, Guid artistId, TopTimeRange range, int rank, DateOnly date, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), UserId = userId, ArtistId = artistId, TimeRange = range, Rank = rank, SnapshotDate = date };
}

public class UserTopTrack
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid TrackId { get; private set; }
    public Track? Track { get; private set; }
    public TopTimeRange TimeRange { get; private set; }
    public int Rank { get; private set; }
    public DateOnly SnapshotDate { get; private set; }

    private UserTopTrack() { }

    public static UserTopTrack Create(Guid userId, Guid trackId, TopTimeRange range, int rank, DateOnly date, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), UserId = userId, TrackId = trackId, TimeRange = range, Rank = rank, SnapshotDate = date };
}

/// <summary>A track in the user's "Liked Songs".</summary>
public class SavedTrack(Guid userId, Guid trackId, DateTimeOffset savedAt)
{
    public Guid UserId { get; private set; } = userId;
    public Guid TrackId { get; private set; } = trackId;
    public Track? Track { get; private set; }
    public DateTimeOffset SavedAt { get; private set; } = savedAt;
}

/// <summary>One play from the user's recently-played history. Unique per user and timestamp, so re-syncing never duplicates.</summary>
public class PlayEvent(Guid userId, Guid trackId, DateTimeOffset playedAt)
{
    public long Id { get; private set; }
    public Guid UserId { get; private set; } = userId;
    public Guid TrackId { get; private set; } = trackId;
    public Track? Track { get; private set; }
    public DateTimeOffset PlayedAt { get; private set; } = playedAt;
}

public class Playlist
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string ExternalId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? ImageUrl { get; private set; }

    /// <summary>True if the user owns it or it's collaborative. Spotify only returns contents for these.</summary>
    public bool IsOwnedOrCollaborative { get; private set; }

    public int TrackCount { get; private set; }
    public List<PlaylistTrack> Tracks { get; private set; } = [];

    private Playlist() { }

    public static Playlist Create(Guid userId, string externalId, string name, string? imageUrl, bool ownedOrCollaborative, int trackCount, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            ExternalId = externalId,
            Name = name,
            ImageUrl = imageUrl,
            IsOwnedOrCollaborative = ownedOrCollaborative,
            TrackCount = trackCount,
        };

    public void SetTracks(IReadOnlyList<Guid> trackIds)
    {
        Tracks.Clear();
        for (var i = 0; i < trackIds.Count; i++)
        {
            Tracks.Add(new PlaylistTrack(Id, i, trackIds[i]));
        }
    }
}

public class PlaylistTrack(Guid playlistId, int position, Guid trackId)
{
    public Guid PlaylistId { get; private set; } = playlistId;
    public int Position { get; private set; } = position;
    public Guid TrackId { get; private set; } = trackId;
}
