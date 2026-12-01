namespace TuneUp.Domain.Integrations;

public enum SyncStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>One import of a user's data from a provider (the spec's SyncHistory). Kept for status display and debugging.</summary>
public class SyncRun
{
    /// <summary>A run that hasn't finished after this long is considered dead (e.g. the server restarted mid-sync).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public MusicProvider Provider { get; private set; }
    public SyncStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>A short, user-safe message. Technical details go to the logs.</summary>
    public string? Error { get; private set; }

    public int ArtistCount { get; private set; }
    public int TrackCount { get; private set; }
    public int PlaylistCount { get; private set; }
    public int NewPlayCount { get; private set; }

    private SyncRun() { }

    public static SyncRun Queue(Guid userId, MusicProvider provider, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), UserId = userId, Provider = provider, Status = SyncStatus.Queued, RequestedAt = now };

    public bool IsActive(DateTimeOffset now) =>
        (Status is SyncStatus.Queued or SyncStatus.Running) && now - RequestedAt < StaleAfter;

    public void Start(DateTimeOffset now)
    {
        Status = SyncStatus.Running;
        StartedAt = now;
    }

    public void Succeed(int artists, int tracks, int playlists, int newPlays, DateTimeOffset now)
    {
        Status = SyncStatus.Succeeded;
        ArtistCount = artists;
        TrackCount = tracks;
        PlaylistCount = playlists;
        NewPlayCount = newPlays;
        CompletedAt = now;
    }

    public void Fail(string error, DateTimeOffset now)
    {
        Status = SyncStatus.Failed;
        Error = error;
        CompletedAt = now;
    }
}
