using TuneUp.Domain.Integrations;

namespace TuneUp.Application.Integrations.Sync;

public interface ISyncRunRepository
{
    Task<SyncRun?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<SyncRun?> GetLatestAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default);

    void Add(SyncRun run);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks every queued/running run as failed. Used at startup: the in-memory queue didn't survive the restart.</summary>
    Task<int> FailUnfinishedAsync(string error, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>Hands sync runs to a background worker so the HTTP request can return right away.</summary>
public interface ISyncQueue
{
    ValueTask EnqueueAsync(Guid syncRunId, CancellationToken cancellationToken = default);
}

public sealed record SyncRunDto(
    Guid Id,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    string? Error,
    int ArtistCount,
    int TrackCount,
    int PlaylistCount,
    int NewPlayCount)
{
    public static SyncRunDto From(SyncRun run) =>
        new(run.Id, run.Status.ToString(), run.RequestedAt, run.CompletedAt, run.Error,
            run.ArtistCount, run.TrackCount, run.PlaylistCount, run.NewPlayCount);
}
