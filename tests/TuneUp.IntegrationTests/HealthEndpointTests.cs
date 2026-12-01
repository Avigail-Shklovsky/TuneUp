using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using TuneUp.IntegrationTests.Infrastructure;

namespace TuneUp.IntegrationTests;

public class HealthEndpointTests(TuneUpApiFactory factory) : IClassFixture<TuneUpApiFactory>
{
    private sealed record HealthCheckEntry(string Name, string Status);
    private sealed record HealthReport(string Status, List<HealthCheckEntry> Checks);

    [Fact]
    public async Task Health_WhenDatabaseIsReachable_ReturnsHealthy()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<HealthReport>();
        Assert.NotNull(report);
        Assert.Equal("Healthy", report.Status);
        var database = Assert.Single(report.Checks, c => c.Name == "database");
        Assert.Equal("Healthy", database.Status);
    }

    [Fact]
    public async Task Health_WhenDatabaseIsUnreachable_Returns503Unhealthy()
    {
        // Point the API at a port where nothing listens, so the database check must fail.
        await using var brokenFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:TuneUp",
                "Server=tcp:127.0.0.1,1;Database=TuneUp_Unreachable;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True");
        });
        var client = brokenFactory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<HealthReport>();
        Assert.NotNull(report);
        Assert.Equal("Unhealthy", report.Status);
    }
}
