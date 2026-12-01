using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using TuneUp.Infrastructure.Integrations.Spotify;

namespace TuneUp.UnitTests.Integrations;

public class SpotifyRetryHandlerTests
{
    /// <summary>Returns the queued responses in order and counts calls.</summary>
    private sealed class ScriptedHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_responses.Count > 1 ? _responses.Dequeue() : _responses.Peek());
        }
    }

    private readonly List<TimeSpan> _waits = [];

    private (HttpClient Client, ScriptedHandler Inner) Create(params HttpResponseMessage[] responses)
    {
        var inner = new ScriptedHandler(responses);
        var handler = new SpotifyRetryHandler(NullLogger<SpotifyRetryHandler>.Instance)
        {
            InnerHandler = inner,
            Delay = (wait, _) => { _waits.Add(wait); return Task.CompletedTask; },
        };
        return (new HttpClient(handler), inner);
    }

    private static HttpResponseMessage TooMany(int retryAfterSeconds)
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds));
        return response;
    }

    [Fact]
    public async Task On429_WaitsForRetryAfter_ThenSucceeds()
    {
        var (client, inner) = Create(TooMany(3), new HttpResponseMessage(HttpStatusCode.OK));

        var response = await client.GetAsync("https://api.example/v1/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, inner.Calls);
        Assert.Equal([TimeSpan.FromSeconds(3)], _waits);
    }

    [Fact]
    public async Task GivesUpAfterMaxAttempts()
    {
        var (client, inner) = Create(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var response = await client.GetAsync("https://api.example/v1/me");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(SpotifyRetryHandler.MaxAttempts, inner.Calls);
    }

    [Fact]
    public async Task VeryLongRetryAfter_IsNotWaitedOut()
    {
        // Quota exhausted for an hour: report it instead of blocking the sync.
        var (client, inner) = Create(TooMany(3600));

        var response = await client.GetAsync("https://api.example/v1/me");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(1, inner.Calls);
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task ClientErrors_AreNotRetried()
    {
        var (client, inner) = Create(new HttpResponseMessage(HttpStatusCode.Forbidden));

        var response = await client.GetAsync("https://api.example/v1/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1, inner.Calls);
    }
}
