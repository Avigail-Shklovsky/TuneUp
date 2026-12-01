using System.Net;
using Microsoft.Extensions.Logging;

namespace TuneUp.Infrastructure.Integrations.Spotify;

/// <summary>
/// Retries GET requests that Spotify rejects temporarily:
/// - 429 Too Many Requests: waits for the Retry-After header (capped), as Spotify asks.
/// - 502/503/504: short backoff.
/// Anything else (or running out of attempts) is passed back to the caller.
/// </summary>
public sealed class SpotifyRetryHandler(ILogger<SpotifyRetryHandler> logger) : DelegatingHandler
{
    public const int MaxAttempts = 4;
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    /// <summary>Overridable so tests don't actually sleep.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var response = await base.SendAsync(request, cancellationToken);

            var retryable = response.StatusCode is HttpStatusCode.TooManyRequests
                or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

            if (!retryable || attempt == MaxAttempts || request.Method != HttpMethod.Get)
            {
                return response;
            }

            var wait = response.StatusCode == HttpStatusCode.TooManyRequests
                ? response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(attempt * 2)
                : TimeSpan.FromSeconds(attempt);

            if (wait > MaxWait)
            {
                // Spotify wants us to back off for a long time (quota exhausted): don't hold a sync open that long.
                return response;
            }

            logger.LogInformation("Spotify {Status} on {Path}; retrying in {Seconds}s (attempt {Attempt}/{Max})",
                (int)response.StatusCode, request.RequestUri?.AbsolutePath, wait.TotalSeconds, attempt + 1, MaxAttempts);
            response.Dispose();
            await Delay(wait, cancellationToken);
        }
    }
}
