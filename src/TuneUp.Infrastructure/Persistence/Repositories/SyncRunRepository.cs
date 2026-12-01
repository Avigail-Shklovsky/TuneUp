using Microsoft.EntityFrameworkCore;
using TuneUp.Application.Integrations.Sync;
using TuneUp.Domain.Integrations;

namespace TuneUp.Infrastructure.Persistence.Repositories;

public sealed class SyncRunRepository(TuneUpDbContext db) : ISyncRunRepository
{
    public Task<SyncRun?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.SyncRuns.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<SyncRun?> GetLatestAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default) =>
        db.SyncRuns
            .Where(r => r.UserId == userId && r.Provider == provider)
            .OrderByDescending(r => r.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(SyncRun run) => db.SyncRuns.Add(run);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);

    public async Task<int> FailUnfinishedAsync(string error, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var unfinished = await db.SyncRuns
            .Where(r => r.Status == SyncStatus.Queued || r.Status == SyncStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var run in unfinished)
        {
            run.Fail(error, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return unfinished.Count;
    }
}
