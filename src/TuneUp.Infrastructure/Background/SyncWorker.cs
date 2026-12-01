using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuneUp.Application.Integrations.Sync;

namespace TuneUp.Infrastructure.Background;

/// <summary>In-process queue of sync runs. Lost on restart; <see cref="SyncWorker"/> marks orphaned runs as failed at startup.</summary>
public sealed class SyncQueue : ISyncQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelReader<Guid> Reader => _channel.Reader;

    public ValueTask EnqueueAsync(Guid syncRunId, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(syncRunId, cancellationToken);
}

/// <summary>
/// Runs queued syncs one at a time in the background, so "Sync now" returns immediately
/// and a slow Spotify never holds an HTTP request open.
/// </summary>
public sealed class SyncWorker(SyncQueue queue, IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<SyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await FailOrphanedRunsAsync(stoppingToken);

        await foreach (var runId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                // A fresh scope (and DbContext) per run.
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ISpotifySyncService>().RunAsync(runId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never let one bad run stop the worker (an unhandled exception here would stop the whole app).
                logger.LogError(ex, "Sync run {RunId} crashed", runId);
            }
        }
    }

    private async Task FailOrphanedRunsAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var runs = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var count = await runs.FailUnfinishedAsync("Interrupted by a server restart. Try again.", timeProvider.GetUtcNow(), stoppingToken);
            if (count > 0)
            {
                logger.LogInformation("Marked {Count} unfinished sync runs as failed after restart", count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. the database isn't migrated yet. Not fatal: stale runs also expire on their own (SyncRun.StaleAfter).
            logger.LogWarning(ex, "Could not clean up unfinished sync runs at startup");
        }
    }
}
